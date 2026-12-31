using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace TouchpadSwitch
{
    /// <summary>主窗口：查看状态、切换禁用/恢复、托盘与全局热键。</summary>
    internal sealed class MainForm : Form
    {
        private const int HotkeyId = 0x7A11;
        private const int WM_HOTKEY = 0x0312;
        private const int MOD_ALT = 0x0001;
        private const int MOD_CONTROL = 0x0002;
        private const int MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, int fsModifiers, int vk);
        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly bool _startMinimized;
        private readonly AppSettings _settings;
        private readonly ToolTip _toolTip = new ToolTip();

        private DeviceSnapshot _snapshot;
        private bool _busy;
        private string _busyText = "";
        private bool _reallyExit;
        private bool _trayHintShown;
        private bool _loadingSettings;
        private bool _hotkeyRegistered;

        private CardPanel _statusCard;
        private Label _stateLabel;
        private Label _deviceLabel;
        private Label _detailLabel;
        private Label _hotkeyLabel;
        private RoundedButton _primaryButton;
        private CheckBox _persistCheck;
        private CheckBox _autoStartCheck;

        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _toggleMenuItem;
        private Icon _trayIcon;

        public MainForm(bool startMinimized)
        {
            _startMinimized = startMinimized;
            _settings = AppSettings.Load();
            _loadingSettings = true;
            BuildUi();
            _persistCheck.Checked = _settings.PersistAcrossReboot;
            _loadingSettings = false;
            BuildTray();

            if (_startMinimized)
            {
                Opacity = 0;
            }
        }

        // ------------------------------------------------------------------ 界面搭建

        private void BuildUi()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "触控板开关";
            ClientSize = new Size(480, 590);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Ui.Bg;
            Font = new Font("Microsoft YaHei UI", 9.5f);
            DoubleBuffered = true;
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }

            Label title = new Label();
            title.Text = "触控板开关";
            title.Font = new Font("Microsoft YaHei UI", 21f, FontStyle.Bold);
            title.ForeColor = Ui.Ink;
            title.AutoSize = true;
            title.Location = new Point(26, 20);
            title.BackColor = Color.Transparent;

            Label subtitle = new Label();
            subtitle.Text = "一键锁定或恢复笔记本触控板";
            subtitle.Font = new Font("Microsoft YaHei UI", 9.5f);
            subtitle.ForeColor = Ui.Muted;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(30, 64);
            subtitle.BackColor = Color.Transparent;

            LinkLabel refreshLink = MakeLink("刷新", 384, 63, delegate
            {
                if (!_busy) RefreshStateAsync();
            });
            LinkLabel diagLink = MakeLink("诊断", 432, 63, delegate { ShowDiagnostics(); });

            _statusCard = new CardPanel();
            _statusCard.Location = new Point(24, 94);
            _statusCard.Size = new Size(432, 184);
            _statusCard.Radius = 20;
            _statusCard.Paint += StatusCard_Paint;

            _stateLabel = new Label();
            _stateLabel.Text = "正在检测…";
            _stateLabel.Font = new Font("Microsoft YaHei UI", 18f, FontStyle.Bold);
            _stateLabel.ForeColor = Ui.Ink;
            _stateLabel.BackColor = Color.White;
            _stateLabel.UseMnemonic = false;
            _stateLabel.AutoSize = false;
            _stateLabel.Location = new Point(144, 40);
            _stateLabel.Size = new Size(272, 38);
            _stateLabel.TextAlign = ContentAlignment.MiddleLeft;

            _deviceLabel = new Label();
            _deviceLabel.Text = "请稍候";
            _deviceLabel.Font = new Font("Microsoft YaHei UI", 10.5f);
            _deviceLabel.ForeColor = Ui.Ink;
            _deviceLabel.BackColor = Color.White;
            _deviceLabel.UseMnemonic = false;
            _deviceLabel.AutoSize = false;
            _deviceLabel.Location = new Point(146, 86);
            _deviceLabel.Size = new Size(270, 24);
            _deviceLabel.AutoEllipsis = true;
            _deviceLabel.TextAlign = ContentAlignment.MiddleLeft;

            _detailLabel = new Label();
            _detailLabel.Text = "正在读取设备状态…";
            _detailLabel.Font = new Font("Microsoft YaHei UI", 9f);
            _detailLabel.ForeColor = Ui.Muted;
            _detailLabel.BackColor = Color.White;
            _detailLabel.UseMnemonic = false;
            _detailLabel.AutoSize = false;
            _detailLabel.Location = new Point(146, 112);
            _detailLabel.Size = new Size(270, 34);
            _detailLabel.TextAlign = ContentAlignment.TopLeft;

            _statusCard.Controls.Add(_stateLabel);
            _statusCard.Controls.Add(_deviceLabel);
            _statusCard.Controls.Add(_detailLabel);

            _primaryButton = new RoundedButton();
            _primaryButton.Location = new Point(24, 294);
            _primaryButton.Size = new Size(432, 58);
            _primaryButton.Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold);
            _primaryButton.Text = "正在检测…";
            _primaryButton.SetColors(Ui.DisabledBg, Ui.DisabledBg);
            _primaryButton.Enabled = false;
            _primaryButton.TabIndex = 0;
            _primaryButton.Click += delegate { ToggleAsync(); };

            CardPanel options = new CardPanel();
            options.Location = new Point(24, 370);
            options.Size = new Size(432, 140);
            options.Radius = 18;

            _persistCheck = new CheckBox();
            _persistCheck.Text = "重启后仍保持禁用";
            _persistCheck.Font = new Font("Microsoft YaHei UI", 10.5f);
            _persistCheck.ForeColor = Ui.Ink;
            _persistCheck.BackColor = Color.White;
            _persistCheck.AutoSize = true;
            _persistCheck.Location = new Point(20, 14);
            _persistCheck.UseMnemonic = false;
            _persistCheck.TabIndex = 1;
            _persistCheck.CheckedChanged += OnPersistChanged;

            Label persistDesc = new Label();
            persistDesc.Text = "勾选后，禁用状态重启后仍保留，直到在此恢复。";
            persistDesc.Font = new Font("Microsoft YaHei UI", 8.5f);
            persistDesc.ForeColor = Ui.Muted;
            persistDesc.BackColor = Color.White;
            persistDesc.AutoSize = true;
            persistDesc.Location = new Point(43, 41);

            _autoStartCheck = new CheckBox();
            _autoStartCheck.Text = "登录 Windows 时自动运行";
            _autoStartCheck.Font = new Font("Microsoft YaHei UI", 10.5f);
            _autoStartCheck.ForeColor = Ui.Ink;
            _autoStartCheck.BackColor = Color.White;
            _autoStartCheck.AutoSize = true;
            _autoStartCheck.Location = new Point(20, 76);
            _autoStartCheck.UseMnemonic = false;
            _autoStartCheck.TabIndex = 2;
            _autoStartCheck.CheckedChanged += OnAutoStartChanged;

            Label autoDesc = new Label();
            autoDesc.Text = "在系统托盘启动，不弹出窗口，也不会弹出 UAC 确认。";
            autoDesc.Font = new Font("Microsoft YaHei UI", 8.5f);
            autoDesc.ForeColor = Ui.Muted;
            autoDesc.BackColor = Color.White;
            autoDesc.AutoSize = true;
            autoDesc.Location = new Point(43, 103);

            options.Controls.Add(_persistCheck);
            options.Controls.Add(persistDesc);
            options.Controls.Add(_autoStartCheck);
            options.Controls.Add(autoDesc);

            _hotkeyLabel = new Label();
            _hotkeyLabel.Text = "快捷键  Ctrl + Alt + T   快速禁用 / 恢复";
            _hotkeyLabel.Font = new Font("Microsoft YaHei UI", 9.5f);
            _hotkeyLabel.ForeColor = Ui.Muted;
            _hotkeyLabel.BackColor = Color.Transparent;
            _hotkeyLabel.AutoSize = false;
            _hotkeyLabel.Location = new Point(28, 520);
            _hotkeyLabel.Size = new Size(430, 22);

            Label footer = new Label();
            footer.Text = "关闭窗口会最小化到托盘；退出程序会自动恢复触控板。";
            footer.Font = new Font("Microsoft YaHei UI", 8.5f);
            footer.ForeColor = Ui.Muted;
            footer.BackColor = Color.Transparent;
            footer.AutoSize = false;
            footer.Location = new Point(28, 552);
            footer.Size = new Size(350, 20);

            LinkLabel exitLink = MakeLink("退出并恢复", 390, 550, delegate { ExitApplication(); });
            exitLink.Font = new Font("Microsoft YaHei UI", 8.5f);
            exitLink.TabIndex = 3;
            refreshLink.TabIndex = 4;
            diagLink.TabIndex = 5;

            _toolTip.AutoPopDelay = 12000;
            _toolTip.InitialDelay = 400;
            _toolTip.ReshowDelay = 200;
            _toolTip.SetToolTip(_persistCheck, "重启后仍保持禁用。需要在本程序中恢复触控板，或取消此选项后重新禁用。");
            _toolTip.SetToolTip(_autoStartCheck, "通过 Windows 任务计划程序在登录后以管理员权限启动，并自动隐藏到托盘。");

            Controls.Add(title);
            Controls.Add(subtitle);
            Controls.Add(refreshLink);
            Controls.Add(diagLink);
            Controls.Add(_statusCard);
            Controls.Add(_primaryButton);
            Controls.Add(options);
            Controls.Add(_hotkeyLabel);
            Controls.Add(footer);
            Controls.Add(exitLink);

            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F5 && !_busy)
                {
                    RefreshStateAsync();
                    e.Handled = true;
                }
            };

            ResumeLayout(false);
            PerformLayout();
        }

        private static LinkLabel MakeLink(string text, int x, int y, EventHandler onClick)
        {
            LinkLabel link = new LinkLabel();
            link.Text = text;
            link.AutoSize = true;
            link.Location = new Point(x, y);
            link.Font = new Font("Microsoft YaHei UI", 9f);
            link.LinkColor = Ui.Blue;
            link.ActiveLinkColor = Ui.BlueHover;
            link.VisitedLinkColor = Ui.Blue;
            link.LinkBehavior = LinkBehavior.HoverUnderline;
            link.BackColor = Color.Transparent;
            link.Cursor = Cursors.Hand;
            link.LinkClicked += delegate { onClick(link, EventArgs.Empty); };
            return link;
        }

        private void BuildTray()
        {
            _trayMenu = new ContextMenuStrip();
            ToolStripMenuItem showItem = new ToolStripMenuItem("打开主窗口");
            showItem.Font = new Font(showItem.Font, FontStyle.Bold);
            showItem.Click += delegate { ShowMainWindow(); };
            _toggleMenuItem = new ToolStripMenuItem("禁用触控板");
            _toggleMenuItem.Click += delegate { if (!_busy) ToggleAsync(); };
            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出并恢复触控板");
            exitItem.Click += delegate { ExitApplication(); };
            _trayMenu.Items.Add(showItem);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_toggleMenuItem);
            _trayMenu.Items.Add(exitItem);

            _tray = new NotifyIcon();
            _tray.ContextMenuStrip = _trayMenu;
            _trayIcon = Ui.CreateTrayIcon(TouchpadState.Enabled);
            _tray.Icon = _trayIcon;
            _tray.Text = "触控板开关 · 正在检测";
            _tray.Visible = true;
            _tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowMainWindow();
            };
        }

        // ------------------------------------------------------------------ 生命周期

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LoadInitialAsync();
        }

        private void RegisterHotkey()
        {
            if (_hotkeyRegistered) return;
            _hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (int)Keys.T);
            if (_hotkeyRegistered)
            {
                _hotkeyLabel.Text = "快捷键  Ctrl + Alt + T   快速禁用 / 恢复";
                _hotkeyLabel.ForeColor = Ui.Muted;
            }
            else
            {
                _hotkeyLabel.Text = "快捷键 Ctrl + Alt + T 已被其他程序占用，可在托盘菜单操作";
                _hotkeyLabel.ForeColor = Ui.Amber;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 窗口句柄重建后，绑定在旧句柄上的全局热键会失效，需要在新句柄上重新注册。
            RegisterHotkey();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (_hotkeyRegistered)
            {
                UnregisterHotKey(Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
            base.OnHandleDestroyed(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startMinimized)
            {
                Hide();
                Opacity = 1;
            }
        }

        private async void LoadInitialAsync()
        {
            bool auto = false;
            try { auto = await Task.Run(delegate { return AutoStart.IsEnabled(); }); }
            catch { }

            _loadingSettings = true;
            _autoStartCheck.Checked = auto;
            _loadingSettings = false;

            if (auto)
            {
                // 程序可能被移动过，或者 exe 改了名字：让任务始终指向当前 exe。
                await Task.Run(delegate { AutoStart.SetEnabled(true, Application.ExecutablePath); });
            }
            await RefreshStateAsync();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 只有用户明确点击“退出并恢复”或系统关机时才真正退出。
            // 点击窗口的 X、按 Alt+F4，以及其他程序发来的 WM_CLOSE，
            // 都应最小化到托盘继续运行。
            // 注意：WinForms 会把直接发来的 WM_CLOSE 报成 TaskManagerClosing，
            // 因此不能把 TaskManagerClosing 当作退出请求。
            bool exitNow = _reallyExit ||
                           e.CloseReason == CloseReason.WindowsShutDown;
            if (!exitNow)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (_busy)
            {
                if (e.CloseReason == CloseReason.UserClosing || _reallyExit)
                {
                    e.Cancel = true;
                    _reallyExit = false;
                    return;
                }
                CleanupResources();
                base.OnFormClosing(e);
                return;
            }

            bool needRestore = (_snapshot != null && _snapshot.State == TouchpadState.Disabled) ||
                               _settings.RecordedDisabledIds.Count > 0;
            if (needRestore)
            {
                DeviceOperationResult result = null;
                try
                {
                    result = DeviceManager.Enable(new List<string>(_settings.RecordedDisabledIds));
                }
                catch (Exception ex)
                {
                    result = new DeviceOperationResult();
                    result.Success = false;
                    result.Message = ex.Message;
                }

                if (result != null && result.Success)
                {
                    _settings.RecordedDisabledIds.Clear();
                    _settings.Save();
                }
                else
                {
                    string msg = result != null ? result.Message : "未知错误";
                    if (e.CloseReason == CloseReason.UserClosing)
                    {
                        DialogResult answer = MessageBox.Show(this,
                            "退出前未能恢复触控板：\n" + msg + "\n\n仍然要退出吗？\n（重启电脑后，非持久禁用会自动恢复。）",
                            "触控板开关", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                        if (answer != DialogResult.Yes)
                        {
                            e.Cancel = true;
                            return;
                        }
                    }
                    else
                    {
                        try
                        {
                            File.AppendAllText(Path.Combine(AppSettings.DataDir, "error.log"),
                                "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] 退出时恢复触控板失败: " + msg + Environment.NewLine,
                                new UTF8Encoding(false));
                        }
                        catch { }
                    }
                }
            }

            CleanupResources();
            base.OnFormClosing(e);
        }

        private void CleanupResources()
        {
            if (_hotkeyRegistered)
            {
                UnregisterHotKey(Handle, HotkeyId);
                _hotkeyRegistered = false;
            }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
                _tray = null;
            }
            if (_trayIcon != null)
            {
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            {
                if (!_busy) ToggleAsync();
                return;
            }
            base.WndProc(ref m);
        }

        // ------------------------------------------------------------------ 事件

        private void OnPersistChanged(object sender, EventArgs e)
        {
            if (_loadingSettings) return;
            _settings.PersistAcrossReboot = _persistCheck.Checked;
            _settings.Save();
        }

        private async void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_loadingSettings) return;
            bool want = _autoStartCheck.Checked;
            _autoStartCheck.Enabled = false;
            string error = await Task.Run(delegate
            {
                return AutoStart.SetEnabled(want, Application.ExecutablePath);
            });
            if (IsDisposed) return;
            _autoStartCheck.Enabled = true;
            if (error != null)
            {
                MessageBox.Show(this, error + "\n\n你可以稍后重试。", "开机自动启动", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _loadingSettings = true;
                _autoStartCheck.Checked = !want;
                _loadingSettings = false;
            }
        }

        // ------------------------------------------------------------------ 核心操作

        private async Task RefreshStateAsync()
        {
            if (_busy) return;
            _busy = true;
            _busyText = "正在检测…";
            UpdateUi();
            try
            {
                List<string> recorded = new List<string>(_settings.RecordedDisabledIds);
                DeviceSnapshot snap = await Task.Run(delegate { return DeviceManager.Scan(recorded); });
                _snapshot = snap;
                if (_snapshot.State == TouchpadState.Enabled && _settings.RecordedDisabledIds.Count > 0)
                {
                    _settings.RecordedDisabledIds.Clear();
                    _settings.Save();
                }
            }
            catch (Exception ex)
            {
                DeviceSnapshot failed = new DeviceSnapshot();
                failed.ScanError = ex.Message;
                _snapshot = failed;
            }
            finally
            {
                _busy = false;
                UpdateUi();
            }
        }

        private async void ToggleAsync()
        {
            if (_busy) return;
            _busy = true;
            _busyText = "正在处理…";
            UpdateUi();

            DeviceOperationResult result = null;
            bool didDisable = false;
            try
            {
                List<string> recorded = new List<string>(_settings.RecordedDisabledIds);
                DeviceSnapshot snap = await Task.Run(delegate { return DeviceManager.Scan(recorded); });
                _snapshot = snap;

                if (snap.State == TouchpadState.Disabled)
                {
                    List<string> ids = new List<string>(_settings.RecordedDisabledIds);
                    result = await Task.Run(delegate { return DeviceManager.Enable(ids); });
                    if (result.Success)
                    {
                        _settings.RecordedDisabledIds.Clear();
                        _settings.Save();
                    }
                }
                else if (snap.State == TouchpadState.Enabled)
                {
                    // 先记住将被禁用的所有节点，禁用到一半失败时也用于回滚和下次恢复。
                    List<string> ids = snap.Targets.Select(delegate(DeviceNode n) { return n.InstanceId; })
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    _settings.RecordedDisabledIds.Clear();
                    _settings.RecordedDisabledIds.AddRange(ids);
                    _settings.Save();
                    bool persist = _persistCheck.Checked;
                    didDisable = true;
                    result = await Task.Run(delegate { return DeviceManager.Disable(snap, persist); });
                }
                else
                {
                    result = new DeviceOperationResult();
                    result.Success = false;
                    result.Message = snap.ScanError.Length > 0 ? "扫描设备失败：" + snap.ScanError : "未检测到可用的触控板。";
                }
            }
            catch (Exception ex)
            {
                result = new DeviceOperationResult();
                result.Success = false;
                result.Message = "操作失败：" + ex.Message;
            }

            // 无论成功与否，都重新扫描以获得执行后的真实状态。
            try
            {
                List<string> rec = new List<string>(_settings.RecordedDisabledIds);
                DeviceSnapshot after = await Task.Run(delegate { return DeviceManager.Scan(rec); });
                _snapshot = after;
                if (_snapshot.State == TouchpadState.Enabled && _settings.RecordedDisabledIds.Count > 0)
                {
                    _settings.RecordedDisabledIds.Clear();
                    _settings.Save();
                }
            }
            catch (Exception ex2)
            {
                if (_snapshot == null) _snapshot = new DeviceSnapshot();
                _snapshot.ScanError = ex2.Message;
            }

            _busy = false;
            UpdateUi();

            if (result == null) return;
            if (!result.Success)
            {
                if (didDisable && _snapshot.State != TouchpadState.Disabled)
                {
                    _settings.RecordedDisabledIds.Clear();
                    _settings.Save();
                }
                ShowError(result.Message);
                return;
            }

            bool expectedOk = didDisable
                ? _snapshot.State == TouchpadState.Disabled
                : _snapshot.State != TouchpadState.Disabled;
            if (!expectedOk && _snapshot.State != TouchpadState.NotFound)
            {
                ShowError(result.Message + "\n\n但界面刷新后状态为：" + StateText(_snapshot.State) + "。请点“刷新”或查看诊断信息。");
                return;
            }

            if (!Visible)
                _tray.ShowBalloonTip(2500, "触控板开关", result.Message, ToolTipIcon.Info);
        }

        private void ShowError(string message)
        {
            if (Visible) MessageBox.Show(this, message, "触控板开关", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            else _tray.ShowBalloonTip(4000, "触控板开关", message, ToolTipIcon.Warning);
        }

        // ------------------------------------------------------------------ 界面刷新

        private static string StateText(TouchpadState state)
        {
            switch (state)
            {
                case TouchpadState.Enabled: return "触控板已启用";
                case TouchpadState.Disabled: return "触控板已禁用";
                case TouchpadState.NotFound: return "未检测到触控板";
                case TouchpadState.Problem: return "设备状态异常";
                default: return "正在检测…";
            }
        }

        private void UpdateUi()
        {
            TouchpadState st = _snapshot != null ? _snapshot.State : TouchpadState.NotFound;
            bool hasState = _snapshot != null;

            _stateLabel.Text = hasState ? StateText(st) : "正在检测…";
            if (!hasState)
            {
                _deviceLabel.Text = "请稍候";
                _detailLabel.Text = "正在读取设备状态…";
            }
            else if (_snapshot.ScanError.Length > 0)
            {
                _deviceLabel.Text = st == TouchpadState.NotFound ? "扫描失败" : _snapshot.PrimaryName;
                _detailLabel.Text = "扫描设备时出错，请打开“诊断”查看。";
            }
            else
            {
                if (!string.IsNullOrEmpty(_snapshot.PrimaryName)) _deviceLabel.Text = _snapshot.PrimaryName;
                else _deviceLabel.Text = "没有匹配的设备";

                if (st == TouchpadState.Enabled)
                {
                    _detailLabel.Text = "已识别 " + _snapshot.Targets.Count + " 个关联设备节点，运行正常。";
                }
                else if (st == TouchpadState.Disabled)
                {
                    _detailLabel.Text = "触控板已停用，点上方按钮即可恢复。";
                }
                else if (st == TouchpadState.NotFound)
                {
                    _detailLabel.Text = "未找到触控板，请确认设备已连接后刷新。";
                }
                else
                {
                    _detailLabel.Text = "设备状态异常，请打开“诊断”查看。";
                }
            }

            if (_busy)
            {
                _primaryButton.Text = _busyText;
                _primaryButton.SetColors(Ui.DisabledBg, Ui.DisabledBg);
                _primaryButton.Enabled = false;
            }
            else if (hasState && st == TouchpadState.Enabled)
            {
                _primaryButton.Text = "禁用触控板";
                _primaryButton.SetColors(Ui.Blue, Ui.BlueHover);
                _primaryButton.Enabled = true;
            }
            else if (hasState && st == TouchpadState.Disabled)
            {
                _primaryButton.Text = "恢复触控板";
                _primaryButton.SetColors(Ui.Green, Ui.GreenHover);
                _primaryButton.Enabled = true;
            }
            else
            {
                _primaryButton.Text = hasState && st == TouchpadState.Problem ? "设备状态异常" : "未检测到触控板";
                _primaryButton.SetColors(Ui.DisabledBg, Ui.DisabledBg);
                _primaryButton.Enabled = false;
            }
            _persistCheck.Enabled = !_busy;
            _statusCard.Invalidate();

            if (_tray != null)
            {
                string trayText = "触控板开关 · " + StateText(st);
                if (trayText.Length > 63) trayText = trayText.Substring(0, 63);
                _tray.Text = trayText;
                _toggleMenuItem.Text = st == TouchpadState.Disabled ? "恢复触控板" : "禁用触控板";
                _toggleMenuItem.Enabled = !_busy && (st == TouchpadState.Enabled || st == TouchpadState.Disabled);
                UpdateTrayIcon(st);
            }
        }

        private void UpdateTrayIcon(TouchpadState st)
        {
            if (_tray == null) return;
            Icon fresh = Ui.CreateTrayIcon(st);
            Icon old = _trayIcon;
            _tray.Icon = fresh;
            _trayIcon = fresh;
            if (old != null) old.Dispose();
        }

        private void StatusCard_Paint(object sender, PaintEventArgs e)
        {
            TouchpadState st = _snapshot != null ? _snapshot.State : TouchpadState.NotFound;
            Color accent = Ui.Blue;
            Color soft = Ui.BlueSoft;
            if (st == TouchpadState.Disabled || st == TouchpadState.Problem)
            {
                accent = Ui.Amber;
                soft = Ui.AmberSoft;
            }
            else if (st == TouchpadState.NotFound)
            {
                accent = Ui.Subtle;
                soft = Ui.GraySoft;
            }
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = DeviceDpi / 96f;
            RectangleF circle = new RectangleF(32f * s, 48f * s, 88f * s, 88f * s);
            using (SolidBrush brush = new SolidBrush(soft))
            {
                g.FillEllipse(brush, circle);
            }
            Ui.DrawTouchpadGlyph(g, circle, accent, soft, st == TouchpadState.Disabled);
        }

        // ------------------------------------------------------------------ 托盘与诊断

        private void ShowMainWindow()
        {
            if (!Visible)
            {
                Show();
                Opacity = 1;
            }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        private void HideToTray()
        {
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray.ShowBalloonTip(3000, "触控板开关仍在运行",
                    "已最小化到系统托盘。双击托盘图标可重新打开；退出程序时会自动恢复触控板。",
                    ToolTipIcon.Info);
            }
        }

        private void ExitApplication()
        {
            if (_busy) return;
            _reallyExit = true;
            Close();
        }

        private void ShowDiagnostics()
        {
            string text;
            if (_snapshot == null)
            {
                text = "正在读取设备状态，请稍后再试。";
            }
            else
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("管理员: 是");
                sb.AppendLine("禁用记录: " + (_settings.RecordedDisabledIds.Count == 0
                    ? "(无)" : string.Join(", ", _settings.RecordedDisabledIds.ToArray())));
                sb.AppendLine();
                sb.Append(DeviceManager.FormatDiagnostics(_snapshot));
                text = sb.ToString();
            }

            using (Form dialog = new Form())
            {
                dialog.Text = "诊断信息";
                dialog.ClientSize = new Size(680, 560);
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.Icon = this.Icon;
                dialog.BackColor = Ui.Bg;
                dialog.Font = new Font("Microsoft YaHei UI", 9f);

                TextBox box = new TextBox();
                box.Multiline = true;
                box.ReadOnly = true;
                box.ScrollBars = ScrollBars.Both;
                box.WordWrap = false;
                box.Dock = DockStyle.Fill;
                box.Font = new Font("Consolas", 9f);
                box.BackColor = Color.White;
                box.Text = text;
                dialog.Controls.Add(box);
                dialog.ShowDialog(this);
            }
        }
    }
}
