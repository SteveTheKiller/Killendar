using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using Killendar.Services;
using Microsoft.Win32;

// Every DllImport in Killendar names a Windows DLL, so none may resolve from beside the exe.
// SQLCipher's native DLL is loaded by full path (SqlCipherBootstrap), not through a DllImport here.
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace Killendar
{
    /// <summary>The older-over-newer check shared by the per-user and all-users install paths.</summary>
    internal static class InstallDowngrade
    {
        /// <summary>True to go ahead. Asks only when both versions parse and the running one is older.</summary>
        internal static bool Accepted(string runningExe, string installedExe,
            Func<string, string?> fileVersion, Func<string, string, bool> ask)
        {
            string runningText = fileVersion(runningExe) ?? "";
            string installedText = fileVersion(installedExe) ?? "";
            if (Version.TryParse(runningText, out var running) && Version.TryParse(installedText, out var installed)
                && running < installed)
                return ask(runningText, installedText);
            return true;
        }
    }

    /// <summary>The all-users install after its downgrade check: the elevated /silent child, then
    /// the per-user copy's removal, the desktop shortcut and the relaunch. The process and file work
    /// is passed in, so the order can be checked without installing anything.</summary>
    internal static class AllUsersInstall
    {
        internal static bool Run(bool wantDesktop, string desktopLink, string machineExe, Func<bool> runElevated,
            Action removePerUser, Action<string, string> createShortcut, Func<bool> relaunch)
        {
            if (!runElevated()) return false;
            // Only ever one install: drop the per-user copy so there is a single Start Menu entry
            // and a single uninstall entry. That removal deletes the per-user desktop shortcut, so
            // the one asked for here, pointing at the machine copy, is made after it.
            removePerUser();
            if (wantDesktop) createShortcut(desktopLink, machineExe);
            return relaunch();
        }

        /// <summary>The same steps for the interface thread. The wait for the elevated child runs on
        /// a pool thread, so the window keeps answering messages, including the WM_SETTINGCHANGE
        /// broadcast the child sends after registering its command path, which otherwise waits on
        /// this unpumped window. The steps after it resume on the caller's thread.</summary>
        internal static async System.Threading.Tasks.Task<bool> RunAsync(bool wantDesktop, string desktopLink, string machineExe,
            Func<bool> runElevated, Action removePerUser, Action<string, string> createShortcut, Func<bool> relaunch)
        {
            bool elevated = await System.Threading.Tasks.Task.Run(runElevated);
            return Run(wantDesktop, desktopLink, machineExe, () => elevated, removePerUser, createShortcut, relaunch);
        }

        /// <summary>Whether the desktop link belongs to the per-user copy. Both scopes use the same
        /// link name, so one that opens the machine copy, or whose target cannot be read, stays.</summary>
        internal static bool PerUserOwnsDesktopLink(string? target, string perUserExe)
            => !string.IsNullOrEmpty(target) && string.Equals(target, perUserExe, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Removes the other copy when Killendar is installed twice. Files go first, and the
    /// registration (uninstall entry, shortcuts, file types, PATH) only once every owned file is
    /// confirmed gone, as the real uninstall does, so a copy running elsewhere is left whole and
    /// still uninstallable instead of orphaned.</summary>
    internal static class InstalledCopyRemoval
    {
        internal static bool Remove(string directory, string[] files, Action removeRegistration)
        {
            KillerFamily.Deployment.InstalledFileCleanup.Remove(directory, files);
            foreach (string path in KillerFamily.Deployment.InstalledFileCleanup.OwnedPaths(directory, files))
                if (!UninstallWorkflow.Absent(path)) return false;
            removeRegistration();
            return true;
        }
    }

    public partial class App
    {
        private static readonly string[] InstalledFiles = { "Killendar.exe" };
        // ============================================================
        // Install state
        // ============================================================

        /// <summary>True when this exe is running from somewhere other than an install location,
        /// i.e. it is the portable copy and could offer to install itself.</summary>
        internal static bool IsPortable()
        {
            try
            {
                string currentExe = Process.GetCurrentProcess().MainModule!.FileName;
                return !string.Equals(currentExe, InstallExe, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(currentExe, MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>True when Killendar is already installed machine-wide.</summary>
        internal static bool MachineInstallExists() => File.Exists(MachineInstallExe);

        private static bool ShowInstallDialog(string message, bool confirmation = false, string? heading = null)
        {
            var dialog = new Controls.ConfirmDialog(heading ?? AppName, message,
                Loc(confirmation ? "Str_Btn_Yes" : "Str_Btn_OK"), confirmation ? Loc("Str_Btn_No") : "");
            if (Current.MainWindow?.IsVisible == true)
                dialog.Owner = Current.MainWindow;
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.ShowInTaskbar = true;
            }
            dialog.ShowDialog();
            return dialog.Confirmed;
        }

        internal static void OfferInstallConflictRepair()
        {
            if (!File.Exists(InstallExe) || !File.Exists(MachineInstallExe)) return;
            string current = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            bool runningMachine = string.Equals(current, MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            bool runningUser = string.Equals(current, InstallExe, StringComparison.OrdinalIgnoreCase);
            if (!runningMachine && !runningUser) return;

            SetupLocale.Apply(LocaleManager.Initialize);
            string heading = Loc("Str_Install_ConflictTitle");
            if (!ShowInstallDialog(Loc(runningMachine ? "Str_Install_ConflictRemovePerUser" : "Str_Install_ConflictRemoveAllUsers"),
                true, heading)) return;

            bool removed;
            if (runningMachine) removed = RemovePerUserInstall();
            else
            {
                try
                {
                    ElevatedStart.RefuseInjectedEnvironment();
                    using var p = Process.Start(new ProcessStartInfo(current, "/remove-machine-conflict")
                    { UseShellExecute = true, Verb = "runas" });
                    if (p == null) return;
                    p.WaitForExit();
                    removed = p.ExitCode == 0;
                }
                catch { return; }   // elevation declined: nothing was touched
            }
            // Both copies remain in full, so this prompt comes back on the next start.
            if (!removed)
                ShowInstallDialog(Loc(runningMachine ? "Str_Install_ConflictBusyPerUser" : "Str_Install_ConflictBusyAllUsers"),
                    heading: heading);
        }

        /// <summary>The elevated half of the conflict repair. Nonzero when the machine copy's files
        /// could not all be removed, in which case its registration is left in place.</summary>
        private static int RemoveMachineInstallConflict()
        {
            bool removed = InstalledCopyRemoval.Remove(MachineInstallDir, InstalledFiles, () =>
            {
                string common = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName);
                try { Registry.LocalMachine.DeleteSubKeyTree(RegKey, false); } catch { }
                try { Registry.LocalMachine.DeleteSubKeyTree(UninstallKey, false); } catch { }
                FileAssociations.Unregister(Registry.LocalMachine);
                try { File.Delete(Path.Combine(common, AppName + ".lnk")); } catch { }
                try { if (Directory.Exists(common)) Directory.Delete(common, false); } catch { }
                Services.CommandLinePath.Unregister(MachineInstallDir, machine: true);
            });
            return removed ? KillerFamily.Deployment.InstallerExitCodes.Success : KillerFamily.Deployment.InstallerExitCodes.Busy;
        }

        /// <summary>
        /// Install, then relaunch from the installed location. An all-users install re-runs this
        /// exe elevated with /silent - the same machine-wide path winget and choco use - so UAC
        /// only appears when the user actually asked for it. False if elevation was declined.
        /// </summary>
        internal static bool InstallAndRelaunch(bool wantDesktop, bool allUsers)
        {
            if (allUsers)
                return AllUsersDowngradeAccepted() && AllUsersInstall.Run(wantDesktop, DesktopLnk, MachineInstallExe,
                    RunElevatedSilentInstall, () => RemovePerUserInstall(), CreateShortcut, RelaunchMachineCopy);

            if (!DoInstall(wantDesktop) || !File.Exists(InstallExe)) return false;
            return new InstallRelaunch().StartInstalled(InstallExe, () => Current.Shutdown());
        }

        /// <summary>InstallAndRelaunch for the install badge, which runs on the interface thread: the
        /// all-users path waits for its elevated child without blocking the dispatcher.</summary>
        internal static async System.Threading.Tasks.Task<bool> InstallAndRelaunchAsync(bool wantDesktop, bool allUsers)
        {
            if (!allUsers) return InstallAndRelaunch(wantDesktop, allUsers: false);
            return AllUsersDowngradeAccepted() && await AllUsersInstall.RunAsync(wantDesktop, DesktopLnk, MachineInstallExe,
                RunElevatedSilentInstall, () => RemovePerUserInstall(), CreateShortcut, RelaunchMachineCopy);
        }

        private static bool AllUsersDowngradeAccepted()
            => !File.Exists(MachineInstallExe)
                || ConfirmDowngrade(Process.GetCurrentProcess().MainModule!.FileName, MachineInstallExe);

        // Settings are deliberately left alone by the per-user removal before this.
        private static bool RelaunchMachineCopy()
            => new InstallRelaunch().StartInstalled(MachineInstallExe, () => Current.Shutdown());

        /// <summary>Runs while Publish holds the source open with no write or delete share, so the
        /// bytes checked here are the bytes hashed and copied. The signature must be valid, name the
        /// publisher, and match the installed copy's publisher when that copy is signed.</summary>
        private static void VerifyInstallSource(string heldSource, string installedExe)
        {
            bool exists = File.Exists(installedExe);
            var installed = exists ? CodeSignature.GetSignerInfo(installedExe) : (false, "", "");
            var incoming = CodeSignature.GetVerifiedSigner(heldSource);
            CheckInstallSource(exists, (installed.Item1, installed.Item2), (incoming.valid, incoming.subject), incoming.key);
        }

        /// <summary>A first install has no installed copy to match, so the incoming file only has to
        /// carry a valid signature from the publisher on a pinned key. Read as an unsigned installed
        /// copy instead, it fell to the development-build rule and refused the signed release (1.4.1).</summary>
        internal static void CheckInstallSource(bool installedExists, (bool valid, string subject) installed,
            (bool valid, string subject) incoming, string? incomingKey)
            => ReleaseIdentity.VerifySigner(installedExists ? installed : incoming, incoming, false, incomingKey: incomingKey);

        /// <summary>Every elevated mode goes through here: the door check (<see cref="ElevatedStart.Enter"/>)
        /// first, and a refusal there is the installer's security exit code, with nothing run.</summary>
        internal static int RunElevatedMode(Action enter, Func<int> mode)
        {
            try { enter(); }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Administrator operation refused: " + ex.Message);
                return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
            }
            return mode();
        }

        private static int RunElevatedMode(Func<int> mode) => RunElevatedMode(ElevatedStart.Enter, mode);

        private static bool ConfirmDowngrade(string runningExe, string installedExe)
            => InstallDowngrade.Accepted(runningExe, installedExe,
                path => FileVersionInfo.GetVersionInfo(path).FileVersion,
                (running, installed) => ShowInstallDialog(string.Format(Loc("Str_Install_Downgrade"), running, installed), true));

        private static string Loc(string key) => UiText.Loc(key);

        /// <summary>Re-run this exe elevated with /silent and wait for it to finish.</summary>
        private static bool RunElevatedSilentInstall()
        {
            try
            {
                ElevatedStart.RefuseInjectedEnvironment();
                var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule!.FileName, "/silent")
                {
                    UseShellExecute = true,
                    Verb = "runas",          // triggers the UAC prompt
                };
                using var p = Process.Start(psi);
                p?.WaitForExit();
                return p is not null && p.ExitCode == 0 && File.Exists(MachineInstallExe);
            }
            catch
            {
                // Declining the UAC prompt throws Win32Exception 1223 (ERROR_CANCELLED).
                return false;
            }
        }

        /// <summary>Remove a per-user install: files, then shortcuts and its HKCU install markers,
        /// which stay when a file could not be removed (false). The settings file in LOCALAPPDATA
        /// is deliberately left alone so theme, accent, locale and window placement survive the
        /// move to a machine-wide install.</summary>
        private static bool RemovePerUserInstall()
            => InstalledCopyRemoval.Remove(InstallDir, InstalledFiles, () =>
            {
                try { if (File.Exists(StartMenuLnk)) File.Delete(StartMenuLnk); } catch { }
                try { if (Directory.Exists(StartMenuDir)) Directory.Delete(StartMenuDir, false); } catch { }
                try
                {
                    if (File.Exists(DesktopLnk) && AllUsersInstall.PerUserOwnsDesktopLink(ShortcutTarget(DesktopLnk), InstallExe))
                        File.Delete(DesktopLnk);
                }
                catch { }
                Services.CommandLinePath.Unregister(InstallDir, machine: false);
                try
                {
                    using var key = Registry.CurrentUser.OpenSubKey(RegKey, writable: true);
                    key?.DeleteValue("Installed", throwOnMissingValue: false);
                    key?.DeleteValue("InstallPath", throwOnMissingValue: false);
                }
                catch { }
                try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); }
                catch { }
                FileAssociations.Unregister(Registry.CurrentUser);
            });

        // ============================================================
        // Silent install - winget / choco / RMM and the Microsoft Store
        // ============================================================

        private static int DoSilentInstall()
        {
            try
            {
                // With admin rights (winget, choco, RMM) the install is machine-wide. Without them,
                // as the Microsoft Store runs installers, it is the normal per-user install with no
                // prompt. The app never needs admin rights.
                bool machine = KillerFamily.Deployment.InstallerExitCodes.IsElevated();
                string installDir = machine ? MachineInstallDir : InstallDir;
                // The same per-folder lease the update helpers take, so an install and an update
                // of one folder never publish over each other.
                using var installLease = KillerFamily.Deployment.InstallerExitCodes.Acquire(AppName, installDir);
                var (valid, _, _, _) = CodeSignature.GetVerifiedSigner(Process.GetCurrentProcess().MainModule!.FileName);
                if (!valid)
                {
                    Console.Error.WriteLine("Silent install refused: EXE has no valid Authenticode signature.");
                    return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
                }

                string installExe = machine ? MachineInstallExe : InstallExe;
                string startMenuDir = machine
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName)
                    : StartMenuDir;
                string startMenuLnk = Path.Combine(startMenuDir, AppName + ".lnk");
                RegistryKey hive = machine ? Registry.LocalMachine : Registry.CurrentUser;

                Directory.CreateDirectory(installDir);
                if (File.Exists(installExe))
                {
                    try { File.SetAttributes(installExe, FileAttributes.Normal); } catch { }
                }
                // The image this process mapped, read through a handle that blocks writers and
                // renames, published only as a hash-matched copy signed on the publisher's pinned
                // key (KSH-SEC-02). Copying by path would install whatever sits at that path now.
                if (File.Exists(installExe))
                {
                    var installed = CodeSignature.GetVerifiedSigner(installExe);
                    if (installed.valid && !CodeSignature.SamePublisher(installed.subject, ReleaseIdentity.PublisherCommonName))
                        throw new System.Security.SecurityException("The installed copy is not signed by the publisher.");
                }
                ExecutableDeployment.InstallRunningImage(installExe, requireSignature: true);
                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(startMenuLnk, installExe);
                WriteInstallKeys(hive, installDir, installExe);
                if (machine) FileAssociations.RegisterMachine(Registry.LocalMachine, Registry.CurrentUser, installExe);
                else FileAssociations.Register(hive, installExe);
                Services.CommandLinePath.Register(installDir, machine);
                return KillerFamily.Deployment.InstallerExitCodes.Success;
            }
            catch (Exception ex)
            {
                // No UI on this path by definition, so the exit code is the only signal a
                // deployment tool gets.
                Console.Error.WriteLine("Silent install failed: " + ex.Message);
                return KillerFamily.Deployment.InstallerExitCodes.FromException(ex);
            }
        }

        // ============================================================
        // Per-user install
        // ============================================================

        private static bool DoInstall(bool wantDesktop)
        {
            string src = Process.GetCurrentProcess().MainModule!.FileName;

            var (valid, _, _) = CodeSignature.GetSignerInfo();
            if (!valid)
            {
                ShowInstallDialog(Loc("Str_Install_Unsigned"));
                return false;
            }

            if (File.Exists(InstallExe) && !ConfirmDowngrade(src, InstallExe)) return false;

            try
            {
                Directory.CreateDirectory(InstallDir);
                if (File.Exists(InstallExe))
                {
                    try { File.SetAttributes(InstallExe, FileAttributes.Normal); } catch { }
                }
                try
                {
                    KillerFamily.Deployment.InstalledImagePublication.Publish(src, InstallExe, () =>
                    {
                        Directory.CreateDirectory(StartMenuDir);
                        CreateShortcut(StartMenuLnk, InstallExe);
                        if (wantDesktop) CreateShortcut(DesktopLnk, InstallExe);
                        WriteInstallKeys(Registry.CurrentUser, InstallDir, InstallExe);
                        FileAssociations.Register(Registry.CurrentUser, InstallExe);
                        Services.CommandLinePath.Register(InstallDir, machine: false);
                    }, verifySource: held => VerifyInstallSource(held, InstallExe));
                }
                catch (Exception copyEx) when (copyEx is UnauthorizedAccessException or IOException)
                {
                    ShowInstallDialog(string.Format(Loc("Str_Install_WriteFailed"), InstallExe, copyEx.Message));
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                ShowInstallDialog(string.Format(Loc("Str_Install_Failed"), ex.Message));
                return false;
            }
        }

        /// <summary>Install markers plus the Add/Remove Programs entry. Same shape for both
        /// scopes; only the hive and the paths differ.</summary>
        private static void WriteInstallKeys(RegistryKey hive, string installDir, string installExe)
        {
            string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

            using (var key = hive.CreateSubKey(RegKey))
            {
                key.SetValue("Installed", 1);
                key.SetValue("InstallPath", installExe);
                key.SetValue("Version", version);
            }

            using (var key = hive.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", AppName);
                key.SetValue("DisplayVersion", version);
                key.SetValue("Publisher", "Steve the Killer");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", installExe + ",0");
                key.SetValue("UninstallString", "\"" + installExe + "\" /uninstall");
                key.SetValue("QuietUninstallString", "\"" + installExe + "\" /uninstall-silent");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetPath)
        {
            // Reflection over IDispatch rather than `dynamic`, so this does not need the
            // Microsoft.CSharp runtime binder at run time.
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is null) return;
                object shell = Activator.CreateInstance(shellType)!;
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, [lnkPath])!;
                var sc = shortcut.GetType();
                sc.InvokeMember("TargetPath", BindingFlags.SetProperty,
                    null, shortcut, [targetPath]);
                sc.InvokeMember("WorkingDirectory", BindingFlags.SetProperty,
                    null, shortcut, [Path.GetDirectoryName(targetPath)!]);
                sc.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            catch { /* best-effort: a missing shortcut is not worth failing an install over */ }
        }

        /// <summary>The program a shortcut opens, or null when it cannot be read.</summary>
        private static string? ShortcutTarget(string lnkPath)
        {
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType is null) return null;
                object shell = Activator.CreateInstance(shellType)!;
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, [lnkPath])!;
                return shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty,
                    null, shortcut, null) as string;
            }
            catch { return null; }
        }

        // ============================================================
        // Uninstall
        // ============================================================

        /// <summary>Machine-wide uninstall entries launch an asInvoker executable. If the
        /// Program Files copy is not already elevated, relaunch that same copy with UAC before
        /// showing the confirmation or touching HKLM/Program Files.</summary>
        private static int? RelaunchMachineUninstallElevatedIfNeeded(bool machine, bool silent, string operationId)
        {
            return UninstallWorkflow.RequestElevation(machine,
                KillerFamily.Deployment.InstallerExitCodes.IsElevated,
                () =>
                {
                    ElevatedStart.RefuseInjectedEnvironment();
                    return Process.Start(new ProcessStartInfo(
                        Process.GetCurrentProcess().MainModule!.FileName,
                        (silent ? "/uninstall-silent " : "/uninstall ") + operationId)
                    {
                        UseShellExecute = true,
                        Verb = "runas",
                    });
                }, ex =>
                {
                    // The console line is a package-manager log and stays English.
                    if (silent) Console.Error.WriteLine("Uninstall could not request administrator access:\n" + ex.Message);
                    else ShowInstallDialog(string.Format(Loc("Str_Uninstall_ElevationFailed"), ex.Message));
                });
        }

        private static string UninstallStagingRoot(bool machine) => machine ? MachineInstallDir
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

        private static int RunUninstallHelper(string[] args)
        {
            if (args.Length != 3 || (args[1] != "machine" && args[1] != "user") || !Guid.TryParseExact(args[2], "N", out _))
                return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
            bool machine = args[1] == "machine";
            if (machine && !KillerFamily.Deployment.InstallerExitCodes.IsElevated())
                return KillerFamily.Deployment.InstallerExitCodes.AccessDenied;
            return machine ? RunElevatedMode(() => RunUninstallWorker(args, machine)) : RunUninstallWorker(args, machine);
        }

        private static int RunUninstallWorker(string[] args, bool machine)
        {
            int result = new DeferredUninstall().RunWorker(Process.GetCurrentProcess().MainModule!.FileName,
                UninstallStagingRoot(machine), machine ? MachineInstallDir : InstallDir, OwnedUninstallFiles(machine),
                machine, args[2], () => RemoveUninstallMetadata(machine),
                removeIntegration: () => RemoveUninstallIntegration(machine),
                isRunning: () => InstanceRunningUnder(machine ? MachineInstallDir : InstallDir));
            // A machine uninstall leaves its worker folder to the restart; a per-user one has no
            // such step, so a hidden process removes the worker folder and the empty install folder.
            if (result == 0 && !machine)
                DeferredUninstall.SchedulePerUserCleanup(
                    DeferredUninstall.OperationDirectory(UninstallStagingRoot(false), args[2]), InstallDir, DeferredUninstall.StartCleanup);
            return result;
        }

        /// <summary>The installed exe plus any update leftovers beside it, so none keep the folder.</summary>
        private static string[] OwnedUninstallFiles(bool machine)
            => DeferredUninstall.OwnedFiles(machine ? MachineInstallDir : InstallDir, InstalledFiles, ExeName);

        /// <summary>True when another Killendar.exe (for example hidden in the tray) runs from the
        /// install folder. This process and its uninstall worker are not counted.</summary>
        internal static bool InstanceRunningUnder(string directory)
        {
            string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            int self = Process.GetCurrentProcess().Id;
            foreach (Process process in Process.GetProcessesByName("Killendar"))
                using (process)
                {
                    try
                    {
                        if (process.Id == self) continue;
                        string image = process.MainModule?.FileName ?? "";
                        if (image.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                            && string.Equals(Path.GetFileName(image), "Killendar.exe", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception
                        || error is InvalidOperationException || error is NotSupportedException) { }
                }
            return false;
        }

        private static int Uninstall(bool silent, string? requestedOperationId)
        {
            string operationId = requestedOperationId ?? Guid.NewGuid().ToString("N");
            if (!Guid.TryParseExact(operationId, "N", out _)) return KillerFamily.Deployment.InstallerExitCodes.SecurityRejected;
            bool machine = string.Equals(Process.GetCurrentProcess().MainModule?.FileName,
                                         MachineInstallExe, StringComparison.OrdinalIgnoreCase);
            string operationDirectory = DeferredUninstall.OperationDirectory(UninstallStagingRoot(machine), operationId);
            int? elevatedResult = RelaunchMachineUninstallElevatedIfNeeded(machine, silent, operationId);
            if (elevatedResult.HasValue)
            {
                Console.Error.WriteLine("Uninstall result: " + elevatedResult.Value + ". Status and retained helper files: " + operationDirectory);
                return elevatedResult.Value;
            }

            if (!silent)
            {
                var confirm = new Controls.ConfirmDialog(
                    Loc("Str_Uninstall_Title"),
                    string.Format(Loc("Str_Uninstall_Body"), operationDirectory),
                    Loc("Str_Btn_Uninstall"),
                    Loc("Str_Btn_Cancel"))
                { WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = true };
                confirm.ShowDialog();
                if (!confirm.Confirmed) return KillerFamily.Deployment.InstallerExitCodes.Cancelled;
            }

            int result = new DeferredUninstall().Start(Process.GetCurrentProcess().MainModule!.FileName,
                UninstallStagingRoot(machine), machine ? MachineInstallDir : InstallDir, OwnedUninstallFiles(machine), machine, operationId);
            Console.Error.WriteLine("Uninstall result: " + result + ". Status and retained helper files: " + operationDirectory);
            if (result != UninstallWorkflow.Pending && !silent)
                ShowInstallDialog(string.Format(Loc("Str_Uninstall_CouldNotStart"), result, operationDirectory));
            return result;
        }

        /// <summary>Shortcuts, PATH, startup and file types: removed while the program is still in
        /// place, so a failure here leaves an uninstall entry that still works.</summary>
        private static void RemoveUninstallIntegration(bool machine)
        {
            string startMenuDir = machine
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), AppName)
                : StartMenuDir;
            string targetDir = machine ? MachineInstallDir : InstallDir;

            string shortcut = Path.Combine(startMenuDir, AppName + ".lnk");
            UninstallWorkflow.DeleteLiteral(shortcut);
            UninstallWorkflow.DeleteLiteral(DesktopLnk);
            if (!UninstallWorkflow.Absent(shortcut) || !UninstallWorkflow.Absent(DesktopLnk))
                throw new IOException("An installed shortcut remains.");
            if (Directory.Exists(startMenuDir) && Directory.GetFileSystemEntries(startMenuDir).Length == 0)
                Directory.Delete(startMenuDir, recursive: false);
            Services.CommandLinePath.Unregister(targetDir, machine);
            using (var environment = (machine ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(machine
                ? @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment" : "Environment"))
            {
                string value = environment?.GetValue("Path", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                if (Services.CommandLinePath.WithoutEntry(value, targetDir) != value)
                    throw new IOException("The installed command path remains registered.");
            }
            if (!KillerFamily.Deployment.StartupRegistration.Set(Services.AppInfo.DisplayName, false))
                throw new UnauthorizedAccessException("The startup registration could not be removed.");
            using (var startup = Registry.CurrentUser.OpenSubKey(KillerFamily.Deployment.StartupRegistration.RunKeyPath))
                if (startup?.GetValue(Services.AppInfo.DisplayName) != null)
                    throw new IOException("The startup registration remains.");

            // Drop the association from the same scope that installed it. Also remove an HKCU
            // shadow left by older machine installs for the account performing this uninstall.
            if (machine)
            {
                FileAssociations.Unregister(Registry.LocalMachine);
                VerifyUninstallAssociations(Registry.LocalMachine);
                FileAssociations.Unregister(Registry.CurrentUser);
                VerifyUninstallAssociations(Registry.CurrentUser);
            }
            else
            {
                FileAssociations.Unregister(Registry.CurrentUser);
                VerifyUninstallAssociations(Registry.CurrentUser);
            }
        }

        private static void RemoveUninstallMetadata(bool machine)
        {
            var hive = machine ? Registry.LocalMachine : Registry.CurrentUser;

            hive.DeleteSubKeyTree(RegKey, throwOnMissingSubKey: false);
            using (var remaining = hive.OpenSubKey(RegKey))
                if (remaining != null) throw new IOException("The install registration remains.");
            // Keep the uninstall entry available until every mandatory cleanup check succeeded.
            hive.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
            using (var remaining = hive.OpenSubKey(UninstallKey))
                if (remaining != null) throw new IOException("The uninstall registration remains.");
        }

        private static void VerifyUninstallAssociations(RegistryKey hive)
        {
            foreach (string key in new[] { @"Software\Classes\" + FileAssociations.ProgId,
                @"Software\Classes\" + FileAssociations.IcsProgId, @"Software\Classes\Applications\Killendar.exe" })
            {
                using var remaining = hive.OpenSubKey(key);
                if (remaining != null) throw new IOException("A Killendar file association remains: " + key);
            }
            using (var calendar = hive.OpenSubKey(@"Software\Classes\" + EventStore.Extension))
                if (Equals(calendar?.GetValue(""), FileAssociations.ProgId))
                    throw new IOException("The Killendar calendar association remains.");
            using (var openWith = hive.OpenSubKey(@"Software\Classes\.ics\OpenWithProgids"))
                if (openWith?.GetValue(FileAssociations.IcsProgId) != null)
                    throw new IOException("The Killendar iCalendar association remains.");
        }
    }
}
