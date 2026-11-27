using System;
using System.IO;
using System.Reflection;
using System.Security;
using Microsoft.Win32;

namespace ElymsPet
{
    /// <summary>只管理本应用的当前用户启动项，便于离线测试隔离系统配置。</summary>
    public interface IStartupRegistrationStore
    {
        string Read();
        void Write(string command);
        void Delete();
    }

    public sealed class StartupRegistrationState
    {
        public bool Registered;
        public bool CurrentExecutable;
        public string Error = "";
    }

    public sealed class StartupRegistration
    {
        public const string StartupArgument = "--startup";
        readonly IStartupRegistrationStore store;
        readonly string executablePath;

        public StartupRegistration(IStartupRegistrationStore store, string executablePath)
        {
            this.store = store;
            this.executablePath = executablePath;
        }

        public static StartupRegistration ForCurrentUser()
        {
            return new StartupRegistration(new WindowsStartupRegistrationStore(), Assembly.GetExecutingAssembly().Location);
        }

        public static string BuildCommand(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)
                || path.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
            {
                throw new ArgumentException("程序路径无效，无法设置开机启动。");
            }
            string command = "\"" + Path.GetFullPath(path) + "\" " + StartupArgument;
            // Windows Run 项的命令行上限包含路径引号和参数。
            if (command.Length > 260)
            {
                throw new ArgumentException("程序路径过长，请移到较短的目录后再开启。");
            }
            return command;
        }

        public StartupRegistrationState Read()
        {
            var state = new StartupRegistrationState();
            try
            {
                string command = store.Read();
                state.Registered = command != null;
                // 读取状态不要求目标仍存在；旧路径失效时仍能关闭或更新启动项。
                state.CurrentExecutable = string.Equals(command, "\"" + executablePath + "\" " + StartupArgument,
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (UnauthorizedAccessException) { state.Error = "无法读取开机启动设置，请检查当前用户的访问权限。"; }
            catch (SecurityException) { state.Error = "系统策略阻止读取开机启动设置。"; }
            catch (IOException) { state.Error = "读取开机启动设置失败，请稍后重试。"; }
            return state;
        }

        public bool SetEnabled(bool enabled, out string error)
        {
            error = "";
            try
            {
                string expected = null;
                if (enabled)
                {
                    expected = BuildCommand(executablePath);
                    if (!File.Exists(executablePath))
                    {
                        error = "当前程序文件已移动或删除，请从保留的程序目录重新打开后再开启。";
                        return false;
                    }
                    store.Write(expected);
                }
                else
                {
                    store.Delete();
                }
                if (!string.Equals(store.Read(), expected, StringComparison.Ordinal))
                {
                    error = "开机启动设置未能保存，请刷新后重试。";
                    return false;
                }
                return true;
            }
            catch (UnauthorizedAccessException) { error = "无法更改开机启动设置，请检查当前用户的访问权限。"; }
            catch (SecurityException) { error = "系统策略阻止更改开机启动设置。"; }
            catch (IOException) { error = "更改开机启动设置失败，请稍后重试。"; }
            catch (ArgumentException e) { error = e.Message; }
            catch (NotSupportedException) { error = "当前程序路径不受支持，请换到本机目录后再开启。"; }
            return false;
        }
    }

    sealed class WindowsStartupRegistrationStore : IStartupRegistrationStore
    {
        const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "ElymsDesktopPet";

        public string Read()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, false))
            {
                if (key == null) { return null; }
                object value = key.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value == null) { return null; }
                // 非字符串旧值也属于本应用的启动项，允许在界面关闭或修复。
                return value as string ?? "";
            }
        }

        public void Write(string command)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                if (key == null) { throw new IOException("Startup key unavailable."); }
                key.SetValue(ValueName, command, RegistryValueKind.String);
            }
        }

        public void Delete()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, true))
            {
                if (key != null) { key.DeleteValue(ValueName, false); }
            }
        }
    }
}
