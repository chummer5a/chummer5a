/*  This file is part of Chummer5a.
 *
 *  Chummer5a is free software: you can redistribute it and/or modify
 *  it under the terms of the GNU General Public License as published by
 *  the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 *
 *  Chummer5a is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU General Public License for more details.
 *
 *  You should have received a copy of the GNU General Public License
 *  along with Chummer5a.  If not, see <http://www.gnu.org/licenses/>.
 *
 *  You can obtain the full source code for Chummer5a at
 *  https://github.com/chummer5a/chummer5a
 */

using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.ComponentModel.Composition.Hosting;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.ApplicationInsights;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.Win32;
using NLog;

namespace Chummer.Plugins
{
    [InheritedExport(typeof(IPlugin))]
    public interface IPlugin : IDisposable
    {
        //only very rudimentary initialization should take place here. Make it QUICK.
        void CustomInitialize(ChummerMainForm mainControl);

        Task<ICollection<TabPage>> GetTabPages(CharacterCareer input, CancellationToken token = default);

        Task<ICollection<TabPage>> GetTabPages(CharacterCreate input, CancellationToken token = default);

        Task<ICollection<ToolStripMenuItem>> GetMenuItems(ToolStripMenuItem menu, CancellationToken token = default);

        [CLSCompliant(false)]
#pragma warning disable CS3010 // CLS-compliant interfaces must have only CLS-compliant members
        ITelemetry SetTelemetryInitialize(ITelemetry telemetry);
#pragma warning restore CS3010 // CLS-compliant interfaces must have only CLS-compliant members

        bool ProcessCommandLine(string parameter);

        Task<ICollection<TreeNode>> GetCharacterRosterTreeNode(CharacterRoster frmCharRoster, bool forceUpdate, CancellationToken token = default);

        UserControl GetOptionsControl();

        string GetSaveToFileElement(Character input);

        void LoadFileElement(Character input, string fileElement);

        void SetIsUnitTest(bool isUnitTest);

        Assembly GetPluginAssembly();

        bool SetCharacterRosterNode(TreeNode objNode);

        Task<bool> DoCharacterList_DragDrop(object sender, DragEventArgs dragEventArgs, TreeView treCharacterList, CancellationToken token = default);
    }

    public class PluginControl : IHasLockObject
    {
        private static readonly Lazy<Logger> s_ObjLogger = new Lazy<Logger>(LogManager.GetCurrentClassLogger);
        private static Logger Log => s_ObjLogger.Value;
        private static CompositionContainer _container;
        public static CompositionContainer Container => _container;
        public string PathToPlugins { get; set; }
        private static AggregateCatalog _objCatalog;
        private static DirectoryCatalog _objMyDirectoryCatalog;
        private FileSystemWatcher _objWatcher;

        //the level-argument is only to absolutely make sure to not spawn processes uncontrolled
        public static bool RegisterChummerProtocol()
        {
            string startupExe = Assembly.GetEntryAssembly()?.Location;
            bool reregisterKey = false;
            using (RegistryKey key = Registry.ClassesRoot.OpenSubKey("Chummer")) //open myApp protocol's subkey
            {
                if (key != null)
                {
                    if (key.GetValue(string.Empty)?.ToString() != "URL: Chummer Protocol")
                        reregisterKey = true;
                    else if (!string.IsNullOrEmpty(key.GetValue("URL Protocol")?.ToString()))
                        reregisterKey = true;
                    else
                    {
                        using (RegistryKey subkey = key.OpenSubKey(@"shell\open\command"))
                        {
                            if (subkey == null)
                                reregisterKey = true;
                            else if (subkey.GetValue(string.Empty)?.ToString() != startupExe + " %1")
                                reregisterKey = true;
                        }
                    }
                }
                else
                {
                    reregisterKey = true;
                }
            }

            if (!reregisterKey)
            {
                Log.Info("Url Protocol Handler for Chummer was already registered!");
                return true;
            }

            try
            {
                AppDomain.CurrentDomain.SetPrincipalPolicy(PrincipalPolicy.WindowsPrincipal);
                return RegisterMyProtocol(startupExe);
            }
            catch (System.Security.SecurityException se)
            {
                Log.Warn(se);
            }
            return true;
        }

        public static bool RegisterMyProtocol(string myAppPath) //myAppPath = full path to your application
        {
            RegistryKey objSoftware = null;
            RegistryKey objClasses = null;
            try
            {
                objSoftware = Registry.CurrentUser.OpenSubKey("Software"); //open myApp protocol's subkey
                // Just in case there's something super-weird going on
                if (objSoftware == null)
                {
                    try
                    {
                        objSoftware = Registry.CurrentUser.CreateSubKey("Software", RegistryKeyPermissionCheck.ReadWriteSubTree);
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Log.Error(e);
                        return false;
                    }

                    if (objSoftware == null)
                    {
                        Log.Error("Software key was successfully accessed, but somehow the key is null.");
                        return false;
                    }
                }

                objClasses = objSoftware.OpenSubKey("Classes", true);
                if (objClasses == null)
                {
                    try
                    {
                        objClasses = objSoftware.CreateSubKey("Classes", RegistryKeyPermissionCheck.ReadWriteSubTree);
                    }
                    catch (UnauthorizedAccessException e)
                    {
                        Log.Error(e);
                        return false;
                    }

                    if (objClasses == null)
                    {
                        Log.Error("Classes key was successfully accessed, but somehow the key is null.");
                        return false;
                    }
                }

                using (RegistryKey keyChummerKey = objClasses.OpenSubKey("Chummer", true) //open myApp protocol's subkey
                                                                                       //if the protocol is not registered yet...we register it
                                                   ?? objClasses.CreateSubKey("Chummer", RegistryKeyPermissionCheck.ReadWriteSubTree))
                {
                    if (keyChummerKey == null)
                    {
                        Log.Error("Chummer key was successfully accessed, but somehow the key is null.");
                        return false;
                    }

                    keyChummerKey.SetValue(string.Empty, "URL: Chummer Protocol");
                    keyChummerKey.SetValue("URL Protocol", string.Empty);

                    using (RegistryKey keyShellCommand = keyChummerKey.OpenSubKey(@"shell\open\command", RegistryKeyPermissionCheck.ReadWriteSubTree)
                                                         ?? keyChummerKey.CreateSubKey(@"shell\open\command", RegistryKeyPermissionCheck.ReadWriteSubTree))
                    {
                        if (keyShellCommand == null)
                        {
                            Log.Error("Shell command key was successfully accessed, but somehow the key is null.");
                            return false;
                        }

                        keyShellCommand.SetValue(string.Empty, myAppPath + " %1");
                        //%1 represents the argument - this tells windows to open this program with an argument / parameter
                    }
                }
            }
            finally
            {
                objClasses?.Close();
                objSoftware?.Close();
            }
            Log.Info("Url Protocol Handler for Chummer registered!");
            return true;
        }

        public void Initialize()
        {
            using (LockObject.EnterWriteLock())
            {
                try
                {
                    RegisterChummerProtocol();
                    if (!GlobalSettings.PluginsEnabled)
                    {
                        Log.Info("Plugins are globally disabled - exiting PluginControl.Initialize()");
                        return;
                    }

                    Log.Info("Plugins are globally enabled - entering PluginControl.Initialize()");

                    string path = Path.Combine(Utils.GetStartupPath, "plugins");
                    path = Path.GetFullPath(path);
                    if (!Directory.Exists(path))
                    {
                        string msg = "Directory " + path + " not found. No Plugins will be available.";
                        throw new ArgumentException(msg);
                    }

                    _objCatalog = new AggregateCatalog();
                    //delete old NeonJungleLC-Plugin
                    Utils.SafeDeleteDirectory(Path.Combine(path, "NeonJungleLC"));

                    bool blnAnyPlugins = false;
                    foreach (string plugindir in Directory.EnumerateDirectories(path))
                    {
                        blnAnyPlugins = true;
                        if (plugindir.Contains("SamplePlugin", Utils.PathStringComparison))
                        {
                            Log.Warn(
                                "Found an old SamplePlugin (not maintaned anymore) and deleteing it to not mess with the plugin catalog composition.");
                            Utils.SafeDeleteDirectory(plugindir);
                            continue;
                        }

                        Log.Trace("Searching in " + plugindir + " for plugin.txt or dlls containing the interface.");
                        //search for a text file that tells me what dll to parse
                        string infofile = Path.Combine(plugindir, "plugin.txt");
                        if (File.Exists(infofile))
                        {
                            Log.Trace(infofile + " found: parsing it!");

                            using (FileStream objFileStream
                                   = new FileStream(infofile, FileMode.Open, FileAccess.Read, FileShare.Read))
                            using (StreamReader file = new StreamReader(objFileStream))
                            {
                                for (string line = file.ReadLine(); line != null; line = file.ReadLine())
                                {
                                    string plugindll = Path.Combine(plugindir, line);
                                    Log.Trace(
                                        infofile + " containes line: " + plugindll + " - trying to find it...");
                                    if (File.Exists(plugindll))
                                    {
                                        FileInfo fi = new FileInfo(plugindll);
                                        _objMyDirectoryCatalog = new DirectoryCatalog(plugindir, fi.Name);
                                        Log.Info("Searching for plugin-interface in dll: " + plugindll);
                                        _objCatalog.Catalogs.Add(_objMyDirectoryCatalog);
                                    }
                                    else
                                    {
                                        Log.Warn("Could not find dll from " + infofile + ": " + plugindll);
                                        _objMyDirectoryCatalog = new DirectoryCatalog(plugindir, "*.dll");
                                        Log.Info("Searching for dlls in path " + _objMyDirectoryCatalog?.FullPath);
                                        _objCatalog.Catalogs.Add(_objMyDirectoryCatalog);
                                    }
                                }
                            }
                        }
                        else
                        {
                            _objMyDirectoryCatalog = new DirectoryCatalog(plugindir, "*.dll");
                            Log.Info("Searching for dlls in path " + _objMyDirectoryCatalog?.FullPath);
                            _objCatalog.Catalogs.Add(_objMyDirectoryCatalog);
                        }
                    }

                    if (!blnAnyPlugins)
                    {
                        throw new ArgumentException("No Plugin-Subdirectories in " + path + " !");
                    }

                    _container = new CompositionContainer(_objCatalog);

                    //Fill the imports of this object
                    StartWatch();
                    try
                    {
                        _container.ComposeParts(this);
                    }
                    catch (ReflectionTypeLoadException e)
                    {
                        e = e.Demystify();
                        TelemetryClient objTelemetry = Program.ChummerTelemetryClient.Value;
                        if (objTelemetry != null)
                        {
                            using (new FetchSafelyFromObjectPool<StringBuilder>(Utils.StringBuilderPool,
                                                                          out StringBuilder sbdLoaderExceptions))
                            {
                                int counter = 0;
                                foreach (Exception except in e.LoaderExceptions)
                                {
                                    Exception innerExcept = except.Demystify();
                                    counter++;
                                    sbdLoaderExceptions
                                        .AppendLine().Append("LoaderException ", counter.ToString(GlobalSettings.InvariantCultureInfo), ": ", innerExcept.Message);
                                    objTelemetry.TrackException(innerExcept);
                                }

                                try
                                {
                                    using (CancellationTokenSource objTimeout
                                           = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                                    {
                                        CancellationToken objTimeoutToken = objTimeout.Token;
                                        Utils.SafelyRunSynchronously(t => objTelemetry.FlushAsync(t),
                                                                     objTimeoutToken);
                                    }
                                }
                                catch (OperationCanceledException)
                                {
                                    //swallow this, we timed out on the flush
                                    Utils.BreakIfDebug();
                                }

                                string msg
                                    = "Plugins (at least not all of them) could not be loaded. Logs are uploaded to the ChummerDevs. Maybe ping one of the Devs on Discord and provide your Installation-id: "
                                      + Properties.Settings.Default.UploadClientId.ToString("D", GlobalSettings.InvariantCultureInfo) + Environment.NewLine + "Exception: "
                                      + Utils.DoubleNewLine + e.ToString() + Utils.DoubleNewLine
                                      + "The LoaderExceptions are: " + Environment.NewLine
                                      + sbdLoaderExceptions.ToString() + Utils.DoubleNewLine;

                                Log.Info(e, msg);
                            }
                        }
                        else
                        {
                            Log.Error(
                                e,
                                "Plugins (at least not all of them) could not be loaded. Please allow logging to upload logs.");
                        }
                    }

                    if (MyPluginsList.Count == 0)
                    {
                        throw new ArgumentException("No plugins found in " + path + ".");
                    }

                    int intPluginsActive = 0;
                    foreach (IPlugin plugin in MyActivePlugins)
                    {
                        try
                        {
                            Log.Info("Initializing Plugin " + plugin);
                            plugin.SetIsUnitTest(Utils.IsUnitTest);
                            plugin.CustomInitialize(Program.MainForm);
                        }
                        catch (ApplicationException)
                        {
                            throw;
                        }
                        catch (Exception e)
                        {
                            e = e.Demystify();
                            Log.Error(e);
#if DEBUG
                            throw;
#endif
                        }
                        ++intPluginsActive;
                    }
                    Log.Info("Plugins active: " + intPluginsActive.ToString(GlobalSettings.InvariantCultureInfo)
                        + " of " + MyPluginsList.Count.ToString(GlobalSettings.InvariantCultureInfo));

                    Log.Info("Initializing Plugins finished.");
                }
                catch (System.Security.SecurityException e)
                {
                    e = e.Demystify();
                    string msg
                        = "Well, the Plugin wanted to do something that requires Admin rights. Let's just ignore this: "
                          + Utils.DoubleNewLine + e.ToString();
                    Log.Warn(e, msg);
                }
                catch (Exception e) when (!(e is ApplicationException))
                {
                    e = e.Demystify();
                    Log.Fatal(e);
                    throw;
                }
            }
        }

        [ImportMany(typeof(IPlugin))]
        public ThreadSafeList<IPlugin> MyPluginsList
        {
            get
            {
                using (LockObject.EnterReadLock())
                    return _lstMyPlugins;
            }
        }

        public IEnumerable<IPlugin> MyPlugins
        {
            get
            {
                using (LockObject.EnterUpgradeableReadLock())
                {
                    foreach (IPlugin plugin in _lstMyPlugins.AsEnumerableWithSideEffects())
                    {
                        yield return plugin;
                    }
                }
            }
        }

        public IEnumerable<IPlugin> MyActivePlugins
        {
            get
            {
                if (!GlobalSettings.PluginsEnabled)
                    yield break;
                foreach (IPlugin plugin in MyPlugins)
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool enabled)
                        || enabled)
                        yield return plugin;
                }
            }
        }

        public async Task<List<IPlugin>> GetMyActivePluginsListAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return new List<IPlugin>();
            IAsyncDisposable objLocker = await LockObject.EnterReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                ThreadSafeList<IPlugin> lstMyPlugins = MyPluginsList;
                List<IPlugin> lstReturn = new List<IPlugin>(await lstMyPlugins.GetCountAsync(token).ConfigureAwait(false));
                await lstMyPlugins.ForEachAsync(plugin =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        lstReturn.Add(plugin);
                }, token).ConfigureAwait(false);

                return lstReturn;
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task<bool> HasAnyActivePluginsAsync(CancellationToken token = default)
        {
            if (!GlobalSettings.PluginsEnabled)
                return false;
            IAsyncDisposable objLocker = await LockObject.EnterReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                return await MyPluginsList.AnyAsync(plugin =>
                    !GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled) || blnEnabled,
                    token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task<int> GetIndexOfActivePluginAsync(IPlugin objPlugin, CancellationToken token = default)
        {
            if (!GlobalSettings.PluginsEnabled)
                return -1;
            IAsyncDisposable objLocker = await LockObject.EnterReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                int intIndex = -1;
                bool blnFound = false;
                await MyPluginsList.ForEachWithBreakAsync(plugin =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled) || blnEnabled)
                    {
                        ++intIndex;
                        if (plugin == objPlugin)
                        {
                            blnFound = true;
                            return true;
                        }
                    }
                    return true;
                }, token).ConfigureAwait(false);
                return blnFound ? intIndex : -1;
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoOverActivePluginsAsync(Action<IPlugin> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsAsync(plugin =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        funcToRun(plugin);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoOverActivePluginsAsync(Action<IPlugin, CancellationToken> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsAsync((plugin, t) =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        funcToRun(plugin, t);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoOverActivePluginsAsync(Func<IPlugin, Task> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsAsync(async plugin =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        await funcToRun(plugin).ConfigureAwait(false);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoOverActivePluginsAsync(Func<IPlugin, CancellationToken, Task> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsAsync(async (plugin, t) =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        await funcToRun(plugin, t).ConfigureAwait(false);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoParallelOverActivePluginsAsync(Action<IPlugin> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsParallelAsync(plugin =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        funcToRun(plugin);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoParallelOverActivePluginsAsync(Action<IPlugin, CancellationToken> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsParallelAsync((plugin, t) =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        funcToRun(plugin, t);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoParallelOverActivePluginsAsync(Func<IPlugin, Task> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsParallelAsync(async plugin =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        await funcToRun(plugin).ConfigureAwait(false);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        public async Task DoParallelOverActivePluginsAsync(Func<IPlugin, CancellationToken, Task> funcToRun, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            if (!GlobalSettings.PluginsEnabled)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await MyPluginsList.ForEachWithSideEffectsParallelAsync(async (plugin, t) =>
                {
                    if (!GlobalSettings.PluginsEnabledDic.TryGetValue(plugin.ToString(), out bool blnEnabled)
                        || blnEnabled)
                        await funcToRun(plugin, t).ConfigureAwait(false);
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        private void StartWatch()
        {
            FileSystemWatcher objNewWatcher = new FileSystemWatcher
            {
                Path = ".",
                NotifyFilter = NotifyFilters.LastWrite
            };
            if (Interlocked.CompareExchange(ref _objWatcher, objNewWatcher, null) == null)
            {
                objNewWatcher.Changed += (_, e) =>
                {
                    if (e.Name.EndsWith(".dll", Utils.PathStringComparison) || e.Name.EndsWith(".exe", Utils.PathStringComparison))
                        Refresh();
                };
                objNewWatcher.EnableRaisingEvents = true;
            }
            else
                objNewWatcher.Dispose();
        }

        public static void Refresh()
        {
            foreach (DirectoryCatalog dCatalog in _objCatalog.Catalogs.Cast<DirectoryCatalog>())
                dCatalog.Refresh();
        }

        internal void LoadPlugins(CustomActivity parentActivity = null)
        {
            using (LockObject.EnterWriteLock())
            {
                try
                {
                    using (Timekeeper.StartSyncron("LoadPlugins", parentActivity,
                                                       CustomActivity.OperationType.DependencyOperation,
                                                       _objMyDirectoryCatalog?.FullPath))
                        Initialize();
                }
                catch (System.Security.SecurityException e)
                {
                    string msg =
                        "Well, something went wrong probably because we are not Admins. Let's just ignore it and move on."
                        + Utils.DoubleNewLine;
                    Log.Warn(e, msg);
                }
                catch (ReflectionTypeLoadException e)
                {
                    e = e.Demystify();
                    using (new FetchSafelyFromObjectPool<StringBuilder>(Utils.StringBuilderPool,
                                                                  out StringBuilder sbdMessage))
                    {
                        sbdMessage.AppendLine("Exception loading plugins: ");
                        foreach (Exception exp in e.LoaderExceptions)
                        {
                            sbdMessage.AppendLine(exp.Demystify().Message);
                        }

                        sbdMessage.AppendLine().Append(e);
                        Log.Warn(e, sbdMessage.ToString());
                    }
                }
                catch (CompositionException e)
                {
                    using (new FetchSafelyFromObjectPool<StringBuilder>(Utils.StringBuilderPool,
                                                                  out StringBuilder sbdMessage))
                    {
                        sbdMessage.AppendLine("Exception loading plugins: ");
                        foreach (CompositionError exp in e.Errors)
                        {
                            sbdMessage.AppendLine(exp.Exception.ToString());
                        }

                        sbdMessage.AppendLine().Append(e);
                        Log.Error(e, sbdMessage.ToString());
                    }
                }
                catch (ApplicationException)
                {
                    throw;
                }
                catch (Exception e)
                {
                    e = e.Demystify();
                    string msg = "Exception loading plugins: " + Utils.DoubleNewLine + e.ToString();
                    Log.Error(e, msg);
                }
            }
        }

        internal async Task CallPlugins(CharacterCareer frmCareer, CustomActivity parentActivity, CancellationToken token = default)
        {
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await DoOverActivePluginsAsync(async (plugin, t) =>
                {
                    using (Timekeeper.StartSyncron("load_plugin_GetTabPage_Career_" + plugin,
                                                       parentActivity,
                                                       CustomActivity.OperationType.DependencyOperation,
                                                       plugin.ToString()))
                    {
                        ICollection<TabPage> pages = await plugin.GetTabPages(frmCareer, t).ConfigureAwait(false);
                        if (pages == null)
                            return;
                        foreach (TabPage page in pages)
                        {
                            if (page != null)
                            {
                                await frmCareer.DoThreadSafeAsync(x =>
                                {
                                    if (!x.TabCharacterTabs.TabPages.Contains(page))
                                        x.TabCharacterTabs.TabPages.Add(page);
                                }, t).ConfigureAwait(false);
                            }
                        }
                    }
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        internal async Task CallPlugins(CharacterCreate frmCreate, CustomActivity parentActivity,
                                        CancellationToken token = default)
        {
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await DoOverActivePluginsAsync(async (plugin, t) =>
                {
                    using (Timekeeper.StartSyncron("load_plugin_GetTabPage_Create_" + plugin, parentActivity,
                                                       CustomActivity.OperationType.DependencyOperation,
                                                       plugin.ToString()))
                    {
                        ICollection<TabPage> pages = await plugin.GetTabPages(frmCreate, t).ConfigureAwait(false);
                        if (pages == null)
                            return;
                        foreach (TabPage page in pages)
                        {
                            if (page != null)
                            {
                                await frmCreate.DoThreadSafeAsync(x =>
                                {
                                    if (!x.TabCharacterTabs.TabPages.Contains(page))
                                        x.TabCharacterTabs.TabPages.Add(page);
                                }, t).ConfigureAwait(false);
                            }
                        }
                    }
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        internal async Task CallPlugins(ToolStripMenuItem menu, CustomActivity parentActivity,
                                        CancellationToken token = default)
        {
            IAsyncDisposable objLocker = await LockObject.EnterUpgradeableReadLockAsync(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                await DoOverActivePluginsAsync(async (plugin, t) =>
                {
                    using (Timekeeper.StartSyncron("load_plugin_GetMenuItems_" + plugin,
                                                       parentActivity,
                                                       CustomActivity.OperationType.DependencyOperation,
                                                       plugin.ToString()))
                    {
                        ICollection<ToolStripMenuItem> menuitems
                            = await plugin.GetMenuItems(menu, t).ConfigureAwait(false);
                        if (menuitems == null)
                            return;
                        foreach (ToolStripMenuItem plugInMenu in menuitems)
                        {
                            if (plugInMenu != null)
                            {
                                await Utils.RunOnMainThreadAsync(() =>
                                {
                                    if (!menu.DropDownItems.Contains(plugInMenu))
                                        menu.DropDownItems.Add(plugInMenu);
                                }, t).ConfigureAwait(false);
                            }
                        }
                    }
                }, token).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }
        }

        private int _intIsDisposed;
        private readonly ThreadSafeList<IPlugin> _lstMyPlugins = new ThreadSafeList<IPlugin>(1);

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (IPlugin plugin in MyPlugins)
                    plugin.Dispose();
                MyPluginsList.Dispose();

                Interlocked.Exchange(ref _objWatcher, null)?.Dispose();
                _container?.Dispose();
                _objCatalog?.Dispose();
                _objMyDirectoryCatalog?.Dispose();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.CompareExchange(ref _intIsDisposed, 1, 0) > 0)
                return;
            using (LockObject.EnterWriteLock())
                Dispose(true);
            LockObject.Dispose();
            GC.SuppressFinalize(this);
        }

        protected virtual async ValueTask DisposeAsync(bool disposing)
        {
            if (disposing)
            {
                await MyPluginsList.ForEachAsync(async plugin =>
                {
                    // ReSharper disable once SuspiciousTypeConversion.Global
                    if (plugin is IAsyncDisposable objAsyncPlugin)
                        await objAsyncPlugin.DisposeAsync().ConfigureAwait(false);
                    else
                        plugin.Dispose();
                }).ConfigureAwait(false);

                await MyPluginsList.DisposeAsync().ConfigureAwait(false);

                Interlocked.Exchange(ref _objWatcher, null)?.Dispose();
                _container?.Dispose();
                _objCatalog?.Dispose();
                _objMyDirectoryCatalog?.Dispose();
            }
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            if (Interlocked.CompareExchange(ref _intIsDisposed, 1, 0) > 0)
                return;
            IAsyncDisposable objLocker = await LockObject.EnterWriteLockAsync().ConfigureAwait(false);
            try
            {
                await DisposeAsync(true).ConfigureAwait(false);
            }
            finally
            {
                await objLocker.DisposeAsync().ConfigureAwait(false);
            }

            await LockObject.DisposeAsync().ConfigureAwait(false);

            GC.SuppressFinalize(this);
        }

        /// <inheritdoc />
        public AsyncFriendlyReaderWriterLock LockObject { get; } = new AsyncFriendlyReaderWriterLock();
    }
}
