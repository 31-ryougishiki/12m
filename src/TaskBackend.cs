using System;
using System.Diagnostics;
using System.IO;

namespace ElymsPet
{
    // 每个任务捕获一次选择。切换设置只影响之后发起的任务。
    public sealed class TaskBackend : IDshStartingSourceClient
    {
        private readonly CodexTask codex;
        public string Name { get { return codex == null ? "DSH" : "Codex"; } }
        public bool UsesCodex { get { return codex != null; } }

        public TaskBackend(PetState settings)
        {
            if (settings.UseCodex)
            {
                codex = new CodexTask(settings.CodexWorkspace);
            }
        }

        public DshJob Start(string task)
        {
            return Start(task, null, null);
        }

        public DshJob Start(string task, Action<string> progress, Func<bool> cancelled)
        {
            bool editing = task != null && task.StartsWith("图谱编辑核实", StringComparison.Ordinal);
            string title = editing ? "图谱编辑 · 阅读本地源码" : "图谱问答 · 阅读本地源码";
            return Start(task, "read-only", title, null, progress, cancelled);
        }

        public DshJob Start(string task, string permission, string title, DshKnowledgeManifest knowledge,
            Action<string> progress = null, Func<bool> cancelled = null)
        {
            if (codex != null)
            {
                return codex.Start(task, permission, title, knowledge, cancelled);
            }
            return DshApi.Start(task, permission, title, knowledge, progress, cancelled);
        }

        public DshJob Poll(string id)
        {
            return codex == null ? DshApi.Poll(id) : codex.Poll(id);
        }

        public bool Cancel(string id)
        {
            return codex == null ? DshApi.Cancel(id) : codex.Cancel(id);
        }

        public DshHealthResult Health()
        {
            try { return codex == null ? DshApi.Health() : codex.Health(); }
            catch (FileNotFoundException e) { return new DshHealthResult { Error = e.Message }; }
            catch (DirectoryNotFoundException e) { return new DshHealthResult { Error = e.Message }; }
        }

        public Action PrepareOpen()
        {
            if (codex != null)
            {
                return codex.PrepareOpen();
            }
            string url = DshApi.BrowserUrl();
            return delegate { using (Process.Start(url)) { } };
        }
    }
}
