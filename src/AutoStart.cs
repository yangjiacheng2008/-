using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace TouchpadSwitch
{
    /// <summary>
    /// 用“任务计划程序”的登录触发器实现开机自启，并以最高权限运行，
    /// 这样登录后不会弹出 UAC 确认框。
    /// </summary>
    internal static class AutoStart
    {
        private const string TaskName = "TouchpadSwitch_Autostart";

        public static bool IsEnabled()
        {
            try
            {
                string output, error;
                int code = Run("/Query /TN \"" + TaskName + "\"", 8000, out output, out error);
                return code == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>返回 null 表示成功，否则返回可展示给用户的错误说明。</summary>
        public static string SetEnabled(bool enabled, string exePath)
        {
            try
            {
                string output, error;
                if (!enabled)
                {
                    int code = Run("/Delete /TN \"" + TaskName + "\" /F", 8000, out output, out error);
                    return code == 0 ? null : "删除开机启动任务失败（退出码 " + code + "）。";
                }

                string user = System.Security.Principal.WindowsIdentity.GetCurrent().Name;
                string file = Path.Combine(AppSettings.DataDir, "autostart.xml");
                File.WriteAllText(file, BuildTaskXml(exePath, user), Encoding.Unicode);
                int createCode = Run("/Create /TN \"" + TaskName + "\" /XML \"" + file + "\" /F", 12000, out output, out error);
                if (createCode != 0)
                {
                    string detail = (error + " " + output).Trim();
                    if (detail.Length > 200) detail = detail.Substring(0, 200);
                    return "创建开机启动任务失败（退出码 " + createCode + "）。" + (detail.Length > 0 ? "\n" + detail : "");
                }
                return null;
            }
            catch (Exception ex)
            {
                return "设置开机启动失败：" + ex.Message;
            }
        }

        private static string BuildTaskXml(string exePath, string user)
        {
            string exe = System.Security.SecurityElement.Escape(exePath);
            string who = System.Security.SecurityElement.Escape(user);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
            sb.AppendLine("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">");
            sb.AppendLine("  <RegistrationInfo>");
            sb.AppendLine("    <Author>TouchpadSwitch</Author>");
            sb.AppendLine("    <Description>登录 Windows 后以管理员权限在系统托盘启动触控板开关。</Description>");
            sb.AppendLine("  </RegistrationInfo>");
            sb.AppendLine("  <Triggers>");
            sb.AppendLine("    <LogonTrigger>");
            sb.AppendLine("      <Enabled>true</Enabled>");
            sb.AppendLine("      <UserId>" + who + "</UserId>");
            sb.AppendLine("    </LogonTrigger>");
            sb.AppendLine("  </Triggers>");
            sb.AppendLine("  <Principals>");
            sb.AppendLine("    <Principal id=\"Author\">");
            sb.AppendLine("      <UserId>" + who + "</UserId>");
            sb.AppendLine("      <LogonType>InteractiveToken</LogonType>");
            sb.AppendLine("      <RunLevel>HighestAvailable</RunLevel>");
            sb.AppendLine("    </Principal>");
            sb.AppendLine("  </Principals>");
            sb.AppendLine("  <Settings>");
            sb.AppendLine("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>");
            sb.AppendLine("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>");
            sb.AppendLine("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>");
            sb.AppendLine("    <AllowHardTerminate>true</AllowHardTerminate>");
            sb.AppendLine("    <StartWhenAvailable>false</StartWhenAvailable>");
            sb.AppendLine("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>");
            sb.AppendLine("    <IdleSettings>");
            sb.AppendLine("      <StopOnIdleEnd>false</StopOnIdleEnd>");
            sb.AppendLine("      <RestartOnIdle>false</RestartOnIdle>");
            sb.AppendLine("    </IdleSettings>");
            sb.AppendLine("    <AllowStartOnDemand>true</AllowStartOnDemand>");
            sb.AppendLine("    <Enabled>true</Enabled>");
            sb.AppendLine("    <Hidden>false</Hidden>");
            sb.AppendLine("    <RunOnlyIfIdle>false</RunOnlyIfIdle>");
            sb.AppendLine("    <WakeToRun>false</WakeToRun>");
            sb.AppendLine("    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>");
            sb.AppendLine("    <Priority>7</Priority>");
            sb.AppendLine("  </Settings>");
            sb.AppendLine("  <Actions Context=\"Author\">");
            sb.AppendLine("    <Exec>");
            sb.AppendLine("      <Command>" + exe + "</Command>");
            sb.AppendLine("      <Arguments>--minimized</Arguments>");
            sb.AppendLine("    </Exec>");
            sb.AppendLine("  </Actions>");
            sb.AppendLine("</Task>");
            return sb.ToString();
        }

        private static int Run(string arguments, int timeoutMs, out string stdout, out string stderr)
        {
            stdout = "";
            stderr = "";
            using (Process p = new Process())
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", arguments);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.Default;
                psi.StandardErrorEncoding = Encoding.Default;
                p.StartInfo = psi;
                p.Start();
                Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                Task<string> errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    stderr = "timeout";
                    return -1;
                }
                stdout = outTask.Result;
                stderr = errTask.Result;
                return p.ExitCode;
            }
        }
    }
}
