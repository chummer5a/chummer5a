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
using System.Diagnostics;
using Chummer.Plugins;
using Microsoft.ApplicationInsights.Channel;
using Microsoft.ApplicationInsights.DataContracts;
using Microsoft.ApplicationInsights.Extensibility;
using NLog;

namespace Chummer
{
    public class CustomTelemetryInitializer : ITelemetryInitializer
    {
        private static readonly Lazy<Logger> s_ObjLogger = new Lazy<Logger>(LogManager.GetCurrentClassLogger);
        private static Logger Log => s_ObjLogger.Value;

        // Set session data:
        //private static string Hostname =  Dns.GetHostName();

        [CLSCompliant(false)]
        public void Initialize(ITelemetry objTelemetry)
        {
            if (objTelemetry == null)
                throw new ArgumentNullException(nameof(objTelemetry));
            TelemetryContext objContext = objTelemetry.Context;
            if (objContext.GlobalProperties.ContainsKey("Milestone"))
                objContext.GlobalProperties["Milestone"] = Utils.IsMilestoneVersion.ToString(GlobalSettings.InvariantCultureInfo);
            else
                objContext.GlobalProperties.Add("Milestone", Utils.IsMilestoneVersion.ToString(GlobalSettings.InvariantCultureInfo));

            objContext.Device.OperatingSystem = Environment.OSVersion.ToString();
            Properties.Settings objDefaultSettings = Properties.Settings.Default;
            if (objDefaultSettings.UploadClientId == Guid.Empty
                //sometimes, there are odd values stored in the UploadClientId.
                || !objDefaultSettings.UploadClientId.ToString().IsGuid())
            {
                objDefaultSettings.UploadClientId = Guid.NewGuid();
                objDefaultSettings.Save();
            }
            objContext.Cloud.RoleInstance = objDefaultSettings.UploadClientId.ToString();
            objContext.Cloud.RoleName = objDefaultSettings.UploadClientId.ToString();
            objContext.Device.Id = Environment.MachineName;
            objContext.Session.Id = objDefaultSettings.UploadClientId.ToString();
            objContext.User.Id = objDefaultSettings.UploadClientId.ToString();

            objContext.Component.Version = Utils.CurrentChummerVersion.ToString();

            if (Debugger.IsAttached)
            {
                //don't fill the "productive" log with garbage from debug sessions
                objContext.InstrumentationKey = "f4b2ea1b-afe4-4bd6-9175-f5bb167a4d8b";
            }
            ITelemetry objLoopTelemetry = objTelemetry;
            foreach (IPlugin objPlugin in Program.PluginLoader.MyActivePlugins)
            {
                try
                {
                    objLoopTelemetry = objPlugin.SetTelemetryInitialize(objLoopTelemetry) ?? objTelemetry;
                }
                catch (Exception e)
                {
                    e = e.Demystify();
                    Log.Error(e);
#if DEBUG
                    throw;
#endif
                }
            }
        }
    }
}
