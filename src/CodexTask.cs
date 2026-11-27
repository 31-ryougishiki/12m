using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;

namespace ElymsPet
{
    public sealed class CodexTask
    {
        public const string Model = "gpt-6.2-sol";
        internal const int TimeoutSeconds = 600;
        private static readonly SemaphoreSlim Slot = new SemaphoreSlim(1, 1);
        private readonly object gate = new object();
        private readonly string workspace;
        private CodexProcessGroup group;
        private DshJob current;
        private bool stopped;

        public CodexTask(string folder)
        {
            workspace = string.IsNullOrWhiteSpace(folder) ? DefaultWorkspace() : folder;
        }

        private static string DefaultWorkspace()
        {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            if (folder.Name.Equals("dist", StringComparison.OrdinalIgnoreCase) && folder.Parent != null &&
                File.Exists(Path.Combine(folder.Parent.FullName, "ElymsPet.csproj")))
            {
                return folder.Parent.FullName;
            }
            return folder.FullName;
        }

        private static string FindCli()
        {
            foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                string folder = entry.Trim().Trim('"');
                if (Path.IsPathRooted(folder))
                {
                    string path = Path.Combine(folder, "codex.exe");
                    if (File.Exists(path)) { return path; }
                }
            }
            string bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
            FileInfo latest = null;
            if (Directory.Exists(bin))
            {
                foreach (var folder in new DirectoryInfo(bin).GetDirectories())
                {
                    var file = new FileInfo(Path.Combine(folder.FullName, "codex.exe"));
                    if (file.Exists && (latest == null || file.LastWriteTimeUtc > latest.LastWriteTimeUtc)) { latest = file; }
                }
            }
            if (latest != null) { return latest.FullName; }
            throw new FileNotFoundException("未找到 codex.exe，请安装 Codex CLI 并登录。");
        }

        private ProcessStartInfo Command(string arguments)
        {
            if (!Path.IsPathRooted(workspace) || !Directory.Exists(workspace))
            {
                throw new DirectoryNotFoundException("Codex 工作目录不存在，请在设置中重新选择。");
            }
            return new ProcessStartInfo(FindCli(), arguments)
            {
                WorkingDirectory = workspace, UseShellExecute = false, CreateNoWindow = true
            };
        }

        public DshHealthResult Health()
        {
            var info = Command("login status");
            info.RedirectStandardOutput = info.RedirectStandardError = true;
            using (var process = Process.Start(info))
            {
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(8000))
                {
                    process.Kill();
                    return new DshHealthResult { Error = "检查 Codex 登录状态超时。" };
                }
                return new DshHealthResult { Ok = process.ExitCode == 0, Workspace = workspace,
                    Error = process.ExitCode == 0 ? "" : "Codex 未就绪，请运行 codex login。" };
            }
        }

        public Action PrepareOpen()
        {
            var info = Command("app .");
            return delegate { using (Process.Start(info)) { } };
        }

        private static DshJob Failure(string message)
        {
            return new DshJob { Status = "error", Error = message };
        }

        public DshJob Start(string task, string permission, string title, DshKnowledgeManifest knowledge, Func<bool> cancelled)
        {
            if (permission != "read-only" && permission != "workspace-write" && permission != "danger-full-access")
            {
                return Failure("无效的 Codex 任务权限。");
            }
            if (string.IsNullOrWhiteSpace(task) || task.Length > 8000) { return Failure("任务须为 1 至 8000 个字符。"); }
            if (NetworkCancellation.IsCancellationRequested || (cancelled != null && cancelled())) { return Failure("任务已取消。"); }
            var prompt = new StringBuilder("你是曳尔沐的工作台执行者。只处理用户委托，在指定工作区操作，不操作桌面、不读取凭据。使用中文返回实际结果。\n");
            string directories = "";
            if (knowledge != null)
            {
                prompt.Append("下列存档文件是参考资料，草稿不能直接执行。修改图谱须按 GRAPH_EDIT.md 提交并核对同一请求的回执。\n");
                prompt.AppendLine(GraphEditing.Json(knowledge));
                if (permission == "workspace-write")
                {
                    string root = Path.GetFullPath(knowledge.root);
                    string parent = Path.GetFullPath(Path.Combine(Storage.Folder, "archives", "knowledge"));
                    if (!string.Equals(Path.GetDirectoryName(root), parent, StringComparison.OrdinalIgnoreCase))
                    {
                        return Failure("存档资料目录无效。");
                    }
                    directories = " --add-dir \"" + root + "\"";
                }
            }
            prompt.AppendLine("用户任务：").Append(task);
            return Launch(task, permission, title, prompt.ToString(), directories, "");
        }

        internal DshJob StartWriting(string prompt)
        {
            // 写作仅消费宿主提供的资料，禁用项目说明、常用工具及用户插件。
            const string options = " --ignore-user-config --ephemeral --disable plugins --disable shell_tool --disable unified_exec -c project_doc_max_bytes=0 -c web_search=\"disabled\"";
            return Launch("", "read-only", "节点讲解写作", prompt, "", options);
        }

        private DshJob Launch(string task, string permission, string title, string prompt, string directories, string options)
        {
            var token = NetworkCancellation.CurrentToken;
            string output = Path.Combine(Path.GetTempPath(), "elyms-codex-" + Guid.NewGuid().ToString("N") + ".txt");
            ProcessStartInfo info;
            try { info = Command("-a never exec --skip-git-repo-check --json -m " + Model + " -s " + permission +
                directories + options + " -o \"" + output + "\" -"); }
            catch (FileNotFoundException e) { return Failure(e.Message); }
            catch (DirectoryNotFoundException e) { return Failure(e.Message); }
            info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
            info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
            lock (gate)
            {
                if (!Slot.Wait(0)) { return Failure("Codex 工作台正忙，请等待当前任务结束。"); }
                current = new DshJob { Id = Guid.NewGuid().ToString("D"), Task = task, Permission = permission,
                    Title = title ?? "", Status = "queued", Cwd = workspace };
                stopped = false;
                try
                {
                    var thread = new Thread(delegate() { Run(info, prompt, output, token); });
                    thread.IsBackground = true;
                    thread.Start();
                }
                catch { Slot.Release(); throw; }
                return current.Snapshot();
            }
        }

        public DshJob Poll(string id)
        {
            lock (gate) { return current != null && current.Id == id ? current.Snapshot() : Failure("Codex 任务不存在。"); }
        }

        public bool Cancel(string id)
        {
            lock (gate)
            {
                if (current == null || current.Id != id || !current.Busy) { return false; }
                stopped = true;
                current.Status = "cancelling";
                if (group != null) { group.Dispose(); }
                return true;
            }
        }

        private void Run(ProcessStartInfo info, string prompt, string output, CancellationToken token)
        {
            var watch = Stopwatch.StartNew();
            string answer = "", error = "";
            bool completed = false, failed = false;
            string id = current.Id;
            try
            {
                using (token.Register(delegate { Cancel(id); }))
                using (var process = new Process { StartInfo = info })
                using (var children = new CodexProcessGroup())
                {
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args)
                    {
                        if (string.IsNullOrEmpty(args.Data)) { return; }
                        CodexEvent value;
                        try { value = GraphEditing.Parse<CodexEvent>(args.Data); }
                        catch (SerializationException) { lock (gate) { failed = true; } return; }
                        if (value == null) { return; }
                        lock (gate)
                        {
                            if (stopped) { return; }
                            if (value.type == "thread.started") { current.SessionId = value.thread_id ?? ""; }
                            if (value.type == "turn.completed") { completed = true; }
                            if (value.type == "turn.failed") { failed = true; }
                            if (value.type == "item.completed" && value.item != null)
                            {
                                if (value.item.type == "agent_message") { current.Progress = DshApi.Clip(value.item.text, 1500); }
                                if (value.item.type == "command_execution" || value.item.type == "mcp_tool_call" ||
                                    value.item.type == "file_change" || value.item.type == "web_search") { current.Tools++; }
                            }
                        }
                    };
                    lock (gate)
                    {
                        if (stopped || token.IsCancellationRequested) { return; }
                        process.Start();
                        children.Attach(process);
                        group = children;
                        current.Status = "running";
                    }
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    byte[] bytes = Encoding.UTF8.GetBytes(prompt);
                    using (Stream input = process.StandardInput.BaseStream) { input.Write(bytes, 0, bytes.Length); }
                    if (!process.WaitForExit(TimeoutSeconds * 1000)) { error = "Codex 任务超时。"; }
                    else
                    {
                        children.Dispose(); // 回收可能继承了输出管道的工具进程。
                        process.WaitForExit(); // 等待最后一条 JSONL 事件交付。
                        if (process.ExitCode != 0 || failed || !completed)
                        {
                            error = "Codex 未完成任务（退出码 " + process.ExitCode + "）。请检查登录、模型权限和额度。";
                        }
                        else if (File.Exists(output) && new FileInfo(output).Length <= 1024 * 1024)
                        {
                            answer = File.ReadAllText(output, Encoding.UTF8).Trim();
                        }
                        if (answer.Length == 0 && error.Length == 0) { error = "Codex 未返回完整的最终答复。"; }
                    }
                }
            }
            catch (Exception ex)
            {
                error = "Codex 执行失败（" + ex.GetType().Name + "）。";
            }
            finally
            {
                try { File.Delete(output); }
                catch (IOException) { error += " 临时答复文件清理失败。"; }
                catch (UnauthorizedAccessException) { error += " 无权清理临时答复文件。"; }
                lock (gate)
                {
                    group = null;
                    current.Seconds = watch.Elapsed.TotalSeconds;
                    current.Error = stopped ? "" : error;
                    current.Status = stopped ? "cancelled" : (error.Length == 0 ? "done" : "error");
                    current.Text = current.Status == "done" ? answer : "";
                    current.Progress = "";
                    Slot.Release();
                }
            }
        }

        [DataContract]
        private sealed class CodexEvent
        {
            [DataMember] public string type { get; set; }
            [DataMember] public string thread_id { get; set; }
            [DataMember] public CodexItem item { get; set; }
        }

        [DataContract]
        private sealed class CodexItem
        {
            [DataMember] public string type { get; set; }
            [DataMember] public string text { get; set; }
        }
    }
}
