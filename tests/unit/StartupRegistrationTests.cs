using System;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ElymsPet
{
    static class StartupRegistrationTests
    {
        static void Check(bool condition, string message)
        {
            if (!condition) { throw new Exception("Startup: " + message); }
            Console.WriteLine("PASS startup: " + message);
        }

        public static void Run(string root)
        {
            string folder = Path.Combine(root, "启动 程序 & companion");
            Directory.CreateDirectory(folder);
            string executable = Path.Combine(folder, "ElymsPet.exe");
            File.WriteAllText(executable, "isolated test fixture; never executed");
            var store = new FakeStore();
            var registration = new StartupRegistration(store, executable);
            string error;
            Check(!registration.Read().Registered && store.Writes == 0, "fresh install stays disabled without writes");
            Check(registration.SetEnabled(true, out error) && error == "", "enable persists and verifies registration");
            Check(store.Command == "\"" + executable + "\" --startup", "spaces Unicode and ampersand stay inside the quoted executable path");
            Check(registration.Read().Registered && registration.Read().CurrentExecutable, "registered executable is recognized");
            Check(registration.SetEnabled(true, out error), "repeated enable succeeds without duplicate startup entries");
            Check(registration.SetEnabled(false, out error) && store.Command == null, "disable removes the application entry");
            Check(registration.SetEnabled(false, out error), "disabling an absent entry is harmless");

            store.Command = "\"C:\\old copy\\ElymsPet.exe\" --startup";
            Check(registration.Read().Registered && !registration.Read().CurrentExecutable, "moved application reports a stale startup path");
            Check(registration.SetEnabled(true, out error) && registration.Read().CurrentExecutable, "explicit repair replaces stale path with current executable");
            store.Command = "";
            Check(registration.Read().Registered && !registration.Read().CurrentExecutable, "empty or malformed old entry can be repaired or removed");

            int writes = store.Writes;
            var missing = new StartupRegistration(store, Path.Combine(folder, "missing.exe"));
            Check(!missing.SetEnabled(true, out error) && store.Writes == writes && error.Length > 0, "missing executable cannot create a startup entry");
            Check(missing.SetEnabled(false, out error), "missing executable does not prevent removing a stale entry");
            foreach (string invalid in new[] { "relative.exe", "C:\\bad\"name.exe", "C:\\bad\nname.exe", "C:\\" + new string('a', 250) + ".exe" })
            {
                var invalidRegistration = new StartupRegistration(store, invalid);
                Check(!invalidRegistration.SetEnabled(true, out error) && store.Writes == writes && error.Length > 0,
                    "invalid or overlong command is rejected before writing");
            }

            store.WriteError = new UnauthorizedAccessException();
            Check(!registration.SetEnabled(true, out error) && !registration.Read().Registered, "write denial is visible and does not claim enabled");
            store.WriteError = null;
            store.IgnoreWrites = true;
            Check(!registration.SetEnabled(true, out error), "write verification detects discarded registration");
            store.IgnoreWrites = false;
            registration.SetEnabled(true, out error);
            store.DeleteError = new SecurityException();
            Check(!registration.SetEnabled(false, out error) && registration.Read().Registered, "delete denial preserves actual enabled state");
            store.DeleteError = null;
            store.ReadError = new IOException();
            Check(registration.Read().Error.Length > 0, "read failure is distinct from disabled");
            store.ReadError = null;

            var panel = new StartupSettingsPanel(registration, false);
            var toggle = (CheckBox)panel.Children[0];
            var status = (TextBlock)panel.Children[1];
            var repair = (Button)panel.Children[2];
            int before = store.Writes;
            panel.RefreshState();
            Check(toggle.IsChecked == true && store.Writes == before, "opening and refreshing settings never rewrite the startup entry");
            store.DeleteError = new UnauthorizedAccessException();
            Click(toggle, false);
            Check(toggle.IsChecked == true && status.Text.Contains("无法更改"), "failed checkbox change rolls back to the actual registration");
            store.DeleteError = null;
            Click(toggle, false);
            Check(toggle.IsChecked == false && store.Command == null, "checkbox disable reaches the store");
            Click(toggle, true);
            Check(toggle.IsChecked == true && registration.Read().CurrentExecutable, "checkbox enable registers the current program");
            store.Command = "old command";
            panel.RefreshState();
            Check(repair.Visibility == Visibility.Visible, "stale registration offers an explicit repair action");
            repair.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(registration.Read().CurrentExecutable && repair.Visibility == Visibility.Collapsed, "repair action updates the registered path");
            store.ReadError = new IOException();
            panel.RefreshState();
            Check(!toggle.IsEnabled && toggle.IsChecked == null && repair.Visibility == Visibility.Visible, "unknown state disables changes and offers retry");
            store.ReadError = null;
            repair.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(toggle.IsEnabled && toggle.IsChecked == true, "retry recovers after a transient read failure");

            var unused = new FakeStore { ReadError = new Exception("preview must not access system settings") };
            var preview = new StartupSettingsPanel(new StartupRegistration(unused, executable), true);
            Click((CheckBox)preview.Children[0], true);
            preview.RefreshState();
            Check(unused.Reads == 0 && unused.Writes == 0 && unused.Deletes == 0 && !((CheckBox)preview.Children[0]).IsEnabled,
                "preview reads and writes no startup settings even when an event is raised");
        }

        static void Click(CheckBox toggle, bool enabled)
        {
            toggle.IsChecked = enabled;
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        sealed class FakeStore : IStartupRegistrationStore
        {
            public string Command;
            public int Reads, Writes, Deletes;
            public bool IgnoreWrites;
            public Exception ReadError, WriteError, DeleteError;

            public string Read()
            {
                Reads++;
                if (ReadError != null) { throw ReadError; }
                return Command;
            }

            public void Write(string command)
            {
                if (WriteError != null) { throw WriteError; }
                Writes++;
                if (!IgnoreWrites) { Command = command; }
            }

            public void Delete()
            {
                if (DeleteError != null) { throw DeleteError; }
                Deletes++;
                Command = null;
            }
        }
    }
}
