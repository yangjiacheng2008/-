using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace TouchpadSwitch
{
    internal static class Program
    {
        private const string MutexName = "Local\\TouchpadSwitch.SingleInstance.v1";

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Any(delegate(string a) { return string.Equals(a, "--diagnose", StringComparison.OrdinalIgnoreCase); }))
                return WriteDiagnostics(args);

            if (!IsAdministrator())
            {
                DialogResult answer = MessageBox.Show(
                    "触控板开关需要管理员权限才能禁用或恢复触控板。\n\n是否以管理员身份重新启动？",
                    "触控板开关", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.Yes)
                {
                    try
                    {
                        string arguments = string.Join(" ", args.Select(QuoteArgument).ToArray());
                        System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath, arguments);
                        psi.UseShellExecute = true;
                        psi.Verb = "runas";
                        System.Diagnostics.Process.Start(psi);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("无法以管理员身份启动：" + ex.Message, "触控板开关", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                return 1;
            }

            bool createdNew;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("触控板开关已经在运行。\n请在系统托盘中找到它的图标。", "触控板开关", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += OnThreadException;

                bool startMinimized = args.Any(delegate(string a)
                {
                    return string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase);
                });
                Application.Run(new MainForm(startMinimized));
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        private static void OnThreadException(object sender, System.Threading.ThreadExceptionEventArgs e)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppSettings.DataDir, "error.log"),
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + e.Exception + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
            MessageBox.Show("发生未预期的错误：\n" + e.Exception.Message, "触控板开关", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private static string QuoteArgument(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            if (s.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0) return s;
            return "\"" + s.Replace("\"", "\\\"") + "\"";
        }

        internal static bool IsAdministrator()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
            {
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        /// <summary>--diagnose 无界面模式：把完整诊断写入文件后退出。</summary>
        private static int WriteDiagnostics(string[] args)
        {
            string output = Path.Combine(AppSettings.DataDir, "diagnose.txt");
            foreach (string arg in args)
            {
                if (arg.StartsWith("--diagnose-out=", StringComparison.OrdinalIgnoreCase))
                    output = arg.Substring("--diagnose-out=".Length).Trim('"');
            }
            try
            {
                AppSettings settings = AppSettings.Load();
                DeviceSnapshot snapshot = DeviceManager.Scan(settings.RecordedDisabledIds);
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("TouchpadSwitch 诊断");
                sb.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("管理员: " + (IsAdministrator() ? "是" : "否"));
                sb.AppendLine("程序: " + Application.ExecutablePath);
                sb.AppendLine("记录: " + (settings.RecordedDisabledIds.Count == 0 ? "(无)" : string.Join(", ", settings.RecordedDisabledIds.ToArray())));
                sb.AppendLine();
                sb.Append(DeviceManager.FormatDiagnostics(snapshot));
                File.WriteAllText(output, sb.ToString(), new UTF8Encoding(false));
                return 0;
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(output, "诊断失败: " + ex, new UTF8Encoding(false)); }
                catch { }
                return 1;
            }
        }
    }
}
