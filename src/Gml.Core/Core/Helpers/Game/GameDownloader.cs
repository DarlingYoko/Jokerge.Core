using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.Installer.Forge;
using CmlLib.Core.Installer.Forge.Versions;
using CmlLib.Core.Installer.NeoForge;
using CmlLib.Core.Installer.NeoForge.Installers;
using CmlLib.Core.Installer.NeoForge.Versions;
using CmlLib.Core.Installers;
using CmlLib.Core.Java;
using CmlLib.Core.ModLoaders.FabricMC;
using CmlLib.Core.ModLoaders.LiteLoader;
using CmlLib.Core.ModLoaders.QuiltMC;
using CmlLib.Core.ProcessBuilder;
using CmlLib.Core.Rules;
using CmlLib.Core.Version;
using Gml.Core.Helpers.Mirrors;
using Gml.Core.Services.System;
using Gml.Models.CmlLib;
using GmlCore.Interfaces.Bootstrap;
using GmlCore.Interfaces.Enums;
using GmlCore.Interfaces.Launcher;
using GmlCore.Interfaces.Procedures;
using GmlCore.Interfaces.User;
using ICSharpCode.SharpZipLib.Zip;

namespace Gml.Core.Helpers.Game;

public class GameDownloader
{
    private readonly string[] _architectures = { "32", "64", "arm", "arm64" };
    private readonly SyncProgress<ByteProgress> _byteProgress;
    private readonly Dictionary<GameLoader, Func<string, string?, CancellationToken, Task<string>>> _downloadMethods;
    private readonly Subject<Exception> _exception = new();
    private readonly SyncProgress<InstallerProgressChangedEventArgs> _fileProgress;
    private readonly ReplaySubject<double> _fullPercentages = new(2);
    private readonly CustomJavaStorage _customJava;
    private readonly HttpClient _httpClient;
    private readonly ILauncherInfo _launcherInfo;

    private readonly ConcurrentDictionary<string, MinecraftLauncher> _launchers = new();
    private readonly ReplaySubject<string> _loadLog = new(50);
    private readonly ReplaySubject<double> _loadPercentages = new(2);
    private readonly INotificationProcedures _notifications;
    private readonly string[] _platforms = { "windows", "osx", "linux" };
    private readonly IGameProfile _profile;
    private readonly ISystemProcedures _systemProcedures;
    private IBootstrapProgram? _bootstrapProgram;
    private string? _buildJavaPath;
    private CancellationTokenSource _cancellationTokenSource;
    private int _currentStep;
    private int _steps;

    public GameDownloader(IGameProfile profile, ILauncherInfo launcherInfo, INotificationProcedures notifications,
        HttpClient httpClient)
    {
        _downloadMethods = new Dictionary<GameLoader, Func<string, string?, CancellationToken, Task<string>>>
        {
            { GameLoader.Vanilla, DownloadVanilla },
            { GameLoader.Forge, DownloadForge },
            { GameLoader.Fabric, DownloadFabric },
            { GameLoader.Quilt, DownloadQuilt },
            { GameLoader.LiteLoader, DownloadLiteLoader },
            { GameLoader.NeoForge, DownloadNeoForge }
        };

        _profile = profile;
        _launcherInfo = launcherInfo;
        _customJava = new CustomJavaStorage(launcherInfo.InstallationDirectory);
        _notifications = notifications;
        _httpClient = httpClient;
        _systemProcedures = launcherInfo.Settings.SystemProcedures;

        _byteProgress = new SyncProgress<ByteProgress>(e => { _loadPercentages.OnNext(e.ToRatio() * 100); });

        var progressSubject = new Subject<string>();

        progressSubject
            .Merge(_systemProcedures.DownloadLogs)
            .Buffer(TimeSpan.FromMilliseconds(300))
            .Select(items => string.Join(Environment.NewLine, items))
            .Subscribe(combinedText =>
            {
                if (!string.IsNullOrEmpty(combinedText)) _loadLog.OnNext(combinedText);
            });

        _fileProgress = new SyncProgress<InstallerProgressChangedEventArgs>(e =>
        {
            if (!string.IsNullOrEmpty(e.Name))
                progressSubject.OnNext($"[{DateTime.Now:HH:m:ss:fff}] [INFO] {e.Name}");
        });

        foreach (var platform in _platforms)
        foreach (var architecture in _architectures)
        {
            profile.ClientPath = Path.Combine(launcherInfo.InstallationDirectory, "game data", profile.Name);
            profile.ReleativePath = Path.Combine("game data", profile.Name);
            var sharedData = Path.Combine(launcherInfo.InstallationDirectory, "shared data");
            var minecraftPath = new CustomMinecraftPath(
                sharedData,
                profile.ClientPath,
                platform,
                architecture
            );
            var launcherParameters = MinecraftLauncherParameters.CreateDefault(minecraftPath, httpClient);
            launcherParameters.HttpClient = httpClient;
            launcherParameters.NativeLibraryExtractor =
                new CustomNativeLibraryExtractor(launcherParameters.RulesEvaluator!);
            var platformName = $"{platform}/{architecture}";
            var platformLauncher = new MinecraftLauncher(launcherParameters)
            {
                RulesContext = new RulesEvaluatorContext(new LauncherOSRule(platform, architecture, string.Empty))
            };

            _launchers.TryAdd(platformName, platformLauncher);
        }
    }

    public IObservable<double> FullPercentages => _fullPercentages;
    public IObservable<double> LoadPercentages => _loadPercentages;
    public IObservable<string> LoadLog => _loadLog.AsObservable();
    public IObservable<Exception> LoadException => _exception;
    public MinecraftLauncher AnyLauncher => _launchers.Values.First();

    public async Task<string> DownloadGame(GameLoader loader, string version, string? launchVersion,
        IBootstrapProgram? bootstrapProgram)
    {
        _cancellationTokenSource = new CancellationTokenSource();
        _profile.State = ProfileState.Loading;

        if (!_downloadMethods.ContainsKey(loader))
        {
            await _notifications.SendMessage("Ошибка", "Попытка создать профиль с неверным загрузчиком",
                NotificationType.Error);
            throw new ArgumentOutOfRangeException(nameof(loader), loader, null);
        }

        _bootstrapProgram = bootstrapProgram;
        _loadPercentages.OnNext(0);
        _fullPercentages.OnNext(0);
        _steps = _launchers.Count + 1;
        _currentStep = 0;

        await CheckBuildJava();
        OnStep();

        var installedVersion =
            await _downloadMethods[loader](version, launchVersion, _cancellationTokenSource.Token);

        if (_bootstrapProgram is not null && MojangJava.IsMojangName(_bootstrapProgram.Name))
            await InstallJava(_bootstrapProgram.Name, _cancellationTokenSource.Token);

        return installedVersion;
    }

    private async Task InstallJava(string javaName, CancellationToken cancellationToken)
    {
        var isInstalled = false;

        foreach (var launcher in _launchers.Values)
        {
            var platform = $"{launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}";
            _loadLog.OnNext($"Downloading {javaName}: {platform}");

            try
            {
                if (await JavaRuntimeInstaller.InstallAsync(launcher, _httpClient, javaName, _fileProgress,
                        _byteProgress, cancellationToken))
                    isInstalled = true;
                else
                    _loadLog.OnNext($"{javaName} is not available for {platform}, the default Java is used");
            }
            catch (Exception exception) when (exception is KeyNotFoundException or HttpRequestException)
            {
                _exception.OnNext(exception);
                _loadLog.OnNext($"{javaName} was not installed for {platform}, the default Java is used");
            }
        }

        if (!isInstalled) throw new InvalidOperationException($"Не удалось установить Java {javaName}");
    }

    /// <summary>
    ///     Path of the profile's Java for the launcher's platform; null (the game's default) when it is
    ///     not chosen or has no build for that platform.
    /// </summary>
    private string? FindJavaPath(MinecraftLauncher launcher)
    {
        if (string.IsNullOrEmpty(_profile.LaunchJavaName)) return null;

        return MojangJava.IsMojangName(_profile.LaunchJavaName)
            ? JavaRuntimeInstaller.FindBinary(launcher, _profile.LaunchJavaName)
            : _customJava.FindBinary(_profile.LaunchJavaName, launcher.RulesContext.OS);
    }

    private void OnStep()
    {
        var percentage = (double)_currentStep / _steps * 100;

        _fullPercentages.OnNext(percentage);

        _currentStep++;
    }

    private async Task<string> DownloadVanilla(string version, string? launchVersion,
        CancellationToken cancellationToken)
    {
        IVersion? installVersion = default;

        foreach (var launcher in _launchers.Values)
            try
            {
                if (_bootstrapProgram is not null && installVersion is null)
                    installVersion = await launcher.GetVersionAsync(version, cancellationToken).AsTask();
                installVersion ??= new MinecraftVersion(version);

                _loadLog.OnNext($"Downloading: {launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}");
                await launcher.InstallAsync(installVersion, _fileProgress, _byteProgress, cancellationToken)
                    .AsTask();
            }
            catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                  or KeyNotFoundException)
            {
                var title =
                    $"{_profile.Name} {launcher.RulesContext.OS.Name} [{launcher.RulesContext.OS.Arch}] пропущен";
                var details =
                    $"Создание профиля {_profile.Name} пропущено для операционной системы {launcher.RulesContext.OS.Name} " +
                    $"с архитектурой {launcher.RulesContext.OS.Arch}. " +
                    $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                await _notifications.SendMessage(title, details, NotificationType.Warn);
                _exception.OnNext(exception);
                _loadLog.OnNext(details);
            }
            catch (Exception exception)
            {
                await _notifications.SendMessage("Ошибка", exception);
                _exception.OnNext(exception);
            }
            finally
            {
                OnStep();
            }

        return await Task.FromResult(version);
    }

    private async Task<string> DownloadForge(string version, string? launchVersion, CancellationToken cancellationToken)
    {
        _loadLog.OnNext("Load starting...");
        var loadVersion = string.Empty;
        var forgeVersions = (await new ForgeInstaller(AnyLauncher).GetForgeVersions(version))
            .OrderByDescending(c => c.IsRecommendedVersion)
            .ThenByDescending(c => c.IsLatestVersion)
            .ToArray();
        var versionMapper = new ForgeInstallerVersionMapper();
        var bestVersion = LoaderVersionSelector.Select(forgeVersions, launchVersion, version,
            c => c.ForgeVersionName, _ => true,
            c => versionMapper.CreateInstaller(c).VersionName);

        foreach (var launcher in _launchers.Values)
            try
            {
                _loadLog.OnNext($"Downloading: {launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}");
                var forge = new ForgeInstaller(launcher);

                loadVersion = await forge.Install(bestVersion, new ForgeInstallOptions
                {
                    SkipIfAlreadyInstalled = false,
                    ByteProgress = _byteProgress,
                    FileProgress = _fileProgress,
                    JavaPath = _buildJavaPath,
                    CancellationToken = cancellationToken
                });
                // var process = await launcher.CreateProcessAsync(loadVersion, new MLaunchOption()).AsTask();
            }
            catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                  or KeyNotFoundException)
            {
                var title =
                    $"{_profile.Name} {launcher.RulesContext.OS.Name} [{launcher.RulesContext.OS.Arch}] пропущен";
                var details =
                    $"Создание профиля {_profile.Name} пропущено для операционной системы {launcher.RulesContext.OS.Name} " +
                    $"с архитектурой {launcher.RulesContext.OS.Arch}. " +
                    $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                await _notifications.SendMessage(title, details, NotificationType.Warn);
                _exception.OnNext(exception);
                _loadLog.OnNext(details);
            }
            catch (Exception exception)
            {
                var message =
                    $"Клиент для {launcher.RulesContext.OS.Name}, {launcher.RulesContext.OS.Arch} не был установлен!";
                await _notifications.SendMessage(message, exception);
                _exception.OnNext(exception);
                _loadLog.OnNext(message);
            }
            finally
            {
                OnStep();
            }

        return await Task.FromResult(loadVersion);
    }

    private async Task<string> DownloadNeoForge(string version, string? launchVersion,
        CancellationToken cancellationToken)
    {
        _loadLog.OnNext("Load starting...");
        var loadVersion = string.Empty;
        var forgeVersions = (await new NeoForgeInstaller(AnyLauncher).GetForgeVersions(version)).ToArray();
        var versionMapper = new NeoForgeInstallerVersionMapper();
        var bestVersion = LoaderVersionSelector.Select(forgeVersions, launchVersion, version,
            c => c.VersionName, _ => true, c => versionMapper.CreateInstaller(c).VersionName);

        foreach (var launcher in _launchers.Values)
            try
            {
                _loadLog.OnNext($"Downloading: {launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}");
                var forge = new NeoForgeInstaller(launcher);

                loadVersion = await forge.Install(bestVersion, new NeoForgeInstallOptions
                {
                    SkipIfAlreadyInstalled = false,
                    ByteProgress = _byteProgress,
                    FileProgress = _fileProgress,
                    JavaPath = _buildJavaPath,
                    CancellationToken = cancellationToken
                });

                var process = await launcher.CreateProcessAsync(loadVersion, new MLaunchOption()).AsTask();
            }
            catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                  or KeyNotFoundException)
            {
                var title =
                    $"{_profile.Name} {launcher.RulesContext.OS.Name} [{launcher.RulesContext.OS.Arch}] пропущен";
                var details =
                    $"Создание профиля {_profile.Name} пропущено для операционной системы {launcher.RulesContext.OS.Name} " +
                    $"с архитектурой {launcher.RulesContext.OS.Arch}. " +
                    $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                await _notifications.SendMessage(title, details, NotificationType.Warn);
                _exception.OnNext(exception);
                _loadLog.OnNext(details);
            }
            catch (Exception exception)
            {
                var message =
                    $"Клиент для {launcher.RulesContext.OS.Name}, {launcher.RulesContext.OS.Arch} не был установлен!";
                await _notifications.SendMessage(message, exception);
                _exception.OnNext(exception);
                _loadLog.OnNext(message);
            }
            finally
            {
                OnStep();
            }

        return await Task.FromResult(loadVersion);
    }

    private async Task<string> DownloadFabric(string version, string? launchVersion,
        CancellationToken cancellationToken)
    {
        var versionName = string.Empty;
        var fabricLoader = new FabricInstaller(_httpClient);
        var loaderVersion = LoaderVersionSelector.Select(await fabricLoader.GetLoaders(version), launchVersion, version,
            c => c.Version, c => c.Stable);

        foreach (var launcher in _launchers.Values)
            try
            {
                _loadLog.OnNext($"Downloading: {launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}");

                var installedName =
                    await fabricLoader.Install(version, loaderVersion.Version!, launcher.MinecraftPath);
                await launcher.InstallAndBuildProcessAsync(installedName, new MLaunchOption(), _fileProgress,
                    _byteProgress, cancellationToken);

                // Only a complete install counts; otherwise the profile would switch to missing files.
                versionName = installedName;
            }
            catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                  or KeyNotFoundException)
            {
                var title =
                    $"{_profile.Name} {launcher.RulesContext.OS.Name} [{launcher.RulesContext.OS.Arch}] пропущен";
                var details =
                    $"Создание профиля {_profile.Name} пропущено для операционной системы {launcher.RulesContext.OS.Name} " +
                    $"с архитектурой {launcher.RulesContext.OS.Arch}. " +
                    $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                await _notifications.SendMessage(title, details, NotificationType.Warn);
                _exception.OnNext(exception);
                _loadLog.OnNext(details);
            }
            catch (Exception exception)
            {
                var message =
                    $"Клиент для {launcher.RulesContext.OS.Name}, {launcher.RulesContext.OS.Arch} не был установлен!";
                await _notifications.SendMessage(message, exception);
                _exception.OnNext(exception);
                _loadLog.OnNext(message);
            }
            finally
            {
                OnStep();
            }

        return versionName;
    }

    private async Task<string> DownloadQuilt(string version, string? launchVersion,
        CancellationToken cancellationToken)
    {
        var versionName = string.Empty;
        var quiltInstaller = new QuiltInstaller(_httpClient);
        var loaderVersion = LoaderVersionSelector.Select(await quiltInstaller.GetLoaders(version), launchVersion, version,
            c => c.Version, c => c.Stable);

        foreach (var launcher in _launchers.Values)
            try
            {
                _loadLog.OnNext($"Downloading: {launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}");

                var installedName =
                    await quiltInstaller.Install(version, loaderVersion.Version!, launcher.MinecraftPath);
                await launcher.InstallAndBuildProcessAsync(installedName, new MLaunchOption(), _fileProgress,
                    _byteProgress, cancellationToken);

                // Only a complete install counts; otherwise the profile would switch to missing files.
                versionName = installedName;
            }
            catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                  or KeyNotFoundException)
            {
                var title =
                    $"{_profile.Name} {launcher.RulesContext.OS.Name} [{launcher.RulesContext.OS.Arch}] пропущен";
                var details =
                    $"Создание профиля {_profile.Name} пропущено для операционной системы {launcher.RulesContext.OS.Name} " +
                    $"с архитектурой {launcher.RulesContext.OS.Arch}. " +
                    $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                await _notifications.SendMessage(title, details, NotificationType.Warn);
                _exception.OnNext(exception);
                _loadLog.OnNext(details);
            }
            catch (Exception exception)
            {
                var message =
                    $"Клиент для {launcher.RulesContext.OS.Name}, {launcher.RulesContext.OS.Arch} не был установлен!";
                await _notifications.SendMessage(message, exception);
                _exception.OnNext(exception);
                _loadLog.OnNext(message);
            }
            finally
            {
                OnStep();
            }

        return versionName;
    }

    private async Task<string> DownloadLiteLoader(string version, string? launchVersion,
        CancellationToken cancellationToken)
    {
        var versionName = string.Empty;
        IVersion? downloadVersion = default;
        var liteLoader = new LiteLoaderInstaller(_httpClient);
        var liteLoaderVersions = await liteLoader.GetAllLiteLoaders();

        foreach (var launcher in _launchers.Values)
            try
            {
                _loadLog.OnNext($"Downloading: {launcher.RulesContext.OS.Name}, arch: {launcher.RulesContext.OS.Arch}");
                var bestLiteLoaderVersion = liteLoaderVersions
                                                .Select(c => c)
                                                .Where(c => c.BaseVersion == version || c.Version == version)
                                                .FirstOrDefault()
                                            ?? throw new InvalidOperationException(
                                                "Выбранная версия не поддерживается");

                if (launcher.RulesContext.OS.Name == "osx") continue;

                var versionMetaData =
                    await launcher.GetVersionAsync(bestLiteLoaderVersion.BaseVersion!, cancellationToken);
                versionName = await liteLoader.Install(bestLiteLoaderVersion, versionMetaData, launcher.MinecraftPath);

                downloadVersion ??= await launcher.GetVersionAsync(versionName, cancellationToken);

                await launcher.InstallAndBuildProcessAsync(versionName, new MLaunchOption(), _fileProgress,
                    _byteProgress, cancellationToken);
            }
            catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                  or KeyNotFoundException)
            {
                var title =
                    $"{_profile.Name} {launcher.RulesContext.OS.Name} [{launcher.RulesContext.OS.Arch}] пропущен";
                var details =
                    $"Создание профиля {_profile.Name} пропущено для операционной системы {launcher.RulesContext.OS.Name} " +
                    $"с архитектурой {launcher.RulesContext.OS.Arch}. " +
                    $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                await _notifications.SendMessage(title, details, NotificationType.Warn);
                _exception.OnNext(exception);
                _loadLog.OnNext(details);
            }
            catch (Exception exception)
            {
                var message =
                    $"Клиент для {launcher.RulesContext.OS.Name}, {launcher.RulesContext.OS.Arch} не был установлен!";
                await _notifications.SendMessage(message, exception);
                _exception.OnNext(exception);
                _loadLog.OnNext(message);
            }
            finally
            {
                OnStep();
            }

        return versionName;
    }

    private async Task CheckBuildJava()
    {
        if (_buildJavaPath is not null && File.Exists(_buildJavaPath)) return;

        var system = SystemService.GetPlatform();
        var javaName = system == "windows" ? "java.exe" : "java";
        var javaDirectory = Path.Combine(_launcherInfo.InstallationDirectory, "temp", "JavaBuild");
        var jdkPath = Path.Combine(javaDirectory, "jdk-22");
        var javaPath = Path.Combine(jdkPath, "jdk-22", "bin", javaName);
        if (!Directory.Exists(javaDirectory) || !File.Exists(javaPath))
        {
            _loadLog.OnNext("Java not installed...");
            Directory.CreateDirectory(javaDirectory);
            // ToDo: Вынести пинг в другой класс
            _loadLog.OnNext("Get Java mirror...");
            var mirrorUrl = await _systemProcedures.GetAvailableMirrorAsync(MirrorsHelper.JavaMirrors);
            _byteProgress.Report(new ByteProgress(0, 100));
            var tempZipFilePath = Path.Combine(javaDirectory, "java.zip");
            _loadLog.OnNext("Start downloading java...");
            await _systemProcedures.DownloadFileAsync(mirrorUrl, tempZipFilePath);
            _loadLog.OnNext("Download complete. Extracting...");
            _systemProcedures.ExtractZipFile(tempZipFilePath, jdkPath);
            _loadLog.OnNext($"Extraction complete. Java executable path: {javaPath}");
            if (system == "linux") _systemProcedures.SetFileExecutable(javaPath);
        }

        _buildJavaPath = javaPath;
    }

    public async Task<Process> GetProcessAsync(IStartupOptions startupOptions, IUser user, bool needDownload,
        string[] jvmArguments, string[] gameArguments)
    {
        if (!_launchers.TryGetValue($"{startupOptions.OsName}/{startupOptions.OsArch}", out var launcher))
        {
            await _notifications.SendMessage("Ошибка", "Выбранная операционная система не поддерживается",
                NotificationType.Error);
            throw new NotSupportedException("Operation system not supported");
        }

        var session = new MSession(user.Name, user.AccessToken, user.Uuid);

        if (needDownload)
            foreach (var anyLauncher in _launchers.Values)
                try
                {
                    await anyLauncher.InstallAndBuildProcessAsync(_profile.LaunchVersion, new MLaunchOption
                    {
                        MinimumRamMb = startupOptions.MinimumRamMb,
                        MaximumRamMb = startupOptions.MaximumRamMb,
                        FullScreen = startupOptions.FullScreen,
                        ScreenHeight = startupOptions.ScreenHeight,
                        ScreenWidth = startupOptions.ScreenWidth,
                        ServerIp = startupOptions.ServerIp,
                        ServerPort = startupOptions.ServerPort,
                        Session = session,
                        ExtraGameArguments = gameArguments.Select(c => new MArgument(c)),
                        ExtraJvmArguments = jvmArguments.Select(c => new MArgument(c))
                    }).AsTask();
                }
                catch (Exception exception) when (exception is DirectoryNotFoundException or ZipException
                                                      or KeyNotFoundException)
                {
                    var title =
                        $"{_profile.Name} {anyLauncher.RulesContext.OS.Name} [{anyLauncher.RulesContext.OS.Arch}] пропущен";
                    var details =
                        $"Создание профиля {_profile.Name} пропущено для операционной системы {anyLauncher.RulesContext.OS.Name} " +
                        $"с архитектурой {anyLauncher.RulesContext.OS.Arch}. " +
                        $"Версия Minecraft {_profile.GameVersion} не поддерживает эту конфигурацию.";
                    await _notifications.SendMessage(title, details, NotificationType.Warn);
                    _exception.OnNext(exception);
                    _loadLog.OnNext(details);
                }
                catch (Exception exception)
                {
                    var message =
                        $"Не удалось восстановить профиль {_profile.Name}, {anyLauncher.RulesContext.OS.Name}, {anyLauncher.RulesContext.OS.Arch}";
                    await _notifications.SendMessage(message, exception);
                    _exception.OnNext(exception);
                    _loadLog.OnNext(message);
                }

        return await launcher.BuildProcessAsync(_profile.LaunchVersion, new MLaunchOption
        {
            JavaPath = FindJavaPath(launcher),
            MinimumRamMb = startupOptions.MinimumRamMb,
            MaximumRamMb = startupOptions.MaximumRamMb,
            FullScreen = startupOptions.FullScreen,
            ScreenHeight = startupOptions.ScreenHeight,
            ScreenWidth = startupOptions.ScreenWidth,
            ServerIp = startupOptions.ServerIp,
            ServerPort = startupOptions.ServerPort,
            Session = session,
            PathSeparator = startupOptions.OsName == "windows" ? ";" : ":",
            ExtraGameArguments = gameArguments.Select(c => new MArgument(c)),
            ExtraJvmArguments = jvmArguments.Select(c => new MArgument(c))
        }).AsTask();
    }

    public bool GetLauncher(string launcherKey, out object launcher)
    {
        var isSuccess = _launchers.TryGetValue(launcherKey, out var returnLauncher);

        launcher = returnLauncher;

        return isSuccess;
    }

    public async Task<bool> Validate()
    {
        foreach (var launcher in _launchers)
            try
            {
                var version = _profile.LaunchVersion ?? throw new Exception("Profile not set");

                await launcher.Value.BuildProcessAsync(version, new MLaunchOption());
            }
            catch (ZipException exception)
            {
            }
            catch (Exception exception)
            {
                _exception.OnNext(exception);
                return false;
            }

        return true;
    }
}
