using System.Windows;
using System.Windows.Controls;

namespace ElymsPet
{
    public sealed class StartupSettingsPanel : StackPanel
    {
        readonly StartupRegistration registration;
        readonly bool preview;
        readonly CheckBox toggle;
        readonly TextBlock status;
        readonly Button repair;
        bool refreshing;
        bool readFailed;

        public StartupSettingsPanel(StartupRegistration registration, bool preview)
        {
            this.registration = registration;
            this.preview = preview;
            toggle = Ui.Check("开机自动启动（登录 Windows 后）", false, Change);
            toggle.Name = "StartupToggle";
            status = ControlWindow.Text("", 12, "#447969");
            repair = Ui.Button("使用当前程序启动", delegate
            {
                if (readFailed) { RefreshState(); }
                else { Change(true); }
            }, false);
            repair.Name = "StartupRepair";
            Children.Add(toggle);
            Children.Add(status);
            Children.Add(repair);
            Children.Add(ControlWindow.Text("仅对当前 Windows 用户生效。登录后只显示桌宠，不弹出控制台。移动程序后，请在这里更新启动路径。", 12, "#795F69"));
            Children.Add(ControlWindow.Text("若已在 Windows 的“启动应用”中禁用曳尔沐，还需在那里重新启用。", 12, "#795F69"));
            RefreshState();
        }

        public void RefreshState()
        {
            refreshing = true;
            try
            {
                if (preview)
                {
                    toggle.IsChecked = false;
                    toggle.IsEnabled = false;
                    repair.Visibility = Visibility.Collapsed;
                    status.Text = "预览模式不会读取或更改开机启动设置。";
                    return;
                }
                StartupRegistrationState state = registration.Read();
                readFailed = state.Error.Length > 0;
                toggle.IsChecked = readFailed ? (bool?)null : state.Registered;
                toggle.IsEnabled = !readFailed;
                repair.Content = readFailed ? "重新读取状态" : "使用当前程序启动";
                repair.Visibility = readFailed || (state.Registered && !state.CurrentExecutable)
                    ? Visibility.Visible : Visibility.Collapsed;
                status.Text = readFailed ? state.Error : !state.Registered ? "未开启。关闭程序不会影响此设置。"
                    : state.CurrentExecutable ? "已登记当前程序，下次登录 Windows 时自动启动。"
                    : "启动项指向其他位置。点击“使用当前程序启动”可更新，也可以关闭此开关移除启动项。";
            }
            finally { refreshing = false; }
        }

        void Change(bool enabled)
        {
            if (preview || refreshing) { return; }
            string error;
            bool saved = registration.SetEnabled(enabled, out error);
            // 失败时重新读取系统值，不能把用户刚点击的状态当作保存成功。
            RefreshState();
            if (!saved) { status.Text = error; }
        }
    }
}
