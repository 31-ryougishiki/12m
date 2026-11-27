using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace ElymsPet
{
    internal static class TaskBackendTests
    {
        // 测试程序在隔离目录以 codex.exe 名称运行时充当 CLI，不读取真实凭据。
        public static int FakeCli(string[] args)
        {
            if (args.Length == 2 && args[0] == "login" && args[1] == "status") { return 0; }
            if (args.Length == 2 && args[0] == "app") { File.WriteAllText("opened", "yes"); return 0; }
            string prompt;
            using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.UTF8)) { prompt = input.ReadToEnd(); }
            File.WriteAllLines("arguments.txt", args);
            File.WriteAllText("prompt.txt", prompt);
            Console.WriteLine("{\"type\":\"thread.started\",\"thread_id\":\"fixture-session\"}");
            if(Array.IndexOf(args,"--ephemeral")>=0)
            {
                string marker=System.Text.RegularExpressions.Regex.Match(prompt,@"\[\[END_[a-f0-9]{32}\]\]").Value;
                string body=prompt.Contains("第二轮流程答疑：")?"{\"Answers\":[{\"Id\":1,\"Accepted\":true,\"Answer\":\"文末回答\"}]}":
                    prompt.Contains("第一轮主体与客体对应审阅：")?"正文修订":"正文初稿";
                string last=args[Array.IndexOf(args,"-o")+1];
                File.WriteAllText(last,body+(prompt.Contains("MISSING_END_FIXTURE")?"":"\n"+marker),Encoding.UTF8);
                Console.WriteLine("{\"type\":\"turn.completed\"}");
                return 0;
            }
            Console.WriteLine("{\"type\":\"item.completed\",\"item\":{\"type\":\"command_execution\"}}");
            if (prompt.Contains("LONG_SOURCE_FIXTURE"))
            {
                var clock = Stopwatch.StartNew();
                while (!File.Exists("allow-source") && clock.ElapsedMilliseconds < 5000) { Thread.Sleep(10); }
            }
            if (prompt.Contains("WAIT_FIXTURE")) { Thread.Sleep(20000); }
            string output = args[Array.IndexOf(args, "-o") + 1];
            string answer = prompt.Contains("图谱编辑核实：")
                ? GraphEditing.Json(new DshEditEvidence { Verified = true, Findings = "已核实 chapter.cs:41",
                    Sources = new System.Collections.Generic.List<string> { SourceUrl } })
                : "已核实 chapter.cs:41";
            File.WriteAllText(output, answer, Encoding.UTF8);
            if (!prompt.Contains("INCOMPLETE_FIXTURE")) { Console.WriteLine("{\"type\":\"turn.completed\"}"); }
            return 0;
        }

        private static readonly string SourceUrl = "https://github.com/org/repo/blob/" + new string('a', 40) + "/chapter.cs#L41";

        private static void CheckExplanationWriter(string folder)
        {
            var writer=new CodexExplanationWriter(folder);
            var context=new[]{new ChatTurn("user",new string('证',18000)+"EVIDENCE_TAIL")};
            var log=new RepositoryExplanationLog();
            Func<ChatTurn[],ChatOutcome> author=t=>writer.Complete(t,log,null);
            var draft=author(context);
            Check(draft.Ok && draft.Text=="正文初稿" && draft.Model==CodexTask.Model,"long-context Codex draft strips completion marker");
            var result=RepositoryExplanationReview.Review(draft,context,t=>new ChatOutcome{Ok=true,
                Text="{\"Questions\":[{\"Passage\":\"正文\",\"Question\":\"代码在哪里？\"}]}"},author,log);
            Check(result.Ok && result.Text.StartsWith("正文修订") && result.Text.Contains("文末回答") &&
                File.ReadAllText(Path.Combine(folder,"prompt.txt")).Contains("EVIDENCE_TAIL"),"revised body and appendix retain the end of long evidence");
            Check(log.Calls.Count==3 && log.Calls[0].Stage=="draft.author" && log.Calls[1].Stage=="objects.author" &&
                log.Calls[2].Stage=="flow.author" && log.Calls.TrueForAll(c=>c.Model==CodexTask.Model&&c.Backend=="Codex"&&c.Ok),
                "all three writing stages record Codex model");
            Check(!writer.Complete(new[]{new ChatTurn("user","MISSING_END_FIXTURE")},log,null).Ok,
                "incomplete final message rejected despite successful process exit");
            Check(!writer.Complete(new[]{new ChatTurn("user",new string('长',240001))},log,null).Ok &&
                File.ReadAllText(Path.Combine(folder,"prompt.txt")).Contains("MISSING_END_FIXTURE"),"oversize context rejected without launching another CLI");
            bool cancelled=false;
            try { writer.Complete(context,log,()=>true); } catch(OperationCanceledException) { cancelled=true; }
            Check(cancelled,"cancelled author does not launch CLI");
        }

        private static void CheckSourceTasks(string folder)
        {
            var settings = new LocalRepositorySettings { Repositories = new System.Collections.Generic.List<LocalRepositoryMapping> {
                new LocalRepositoryMapping { Repository = "org/repo", Folder = folder } } };
            var backend = new TaskBackend(new PetState { UseCodex = true, CodexWorkspace = folder });
            var reader = new DshSourceResearch(settings, new[] { SourceUrl }, "chapter", backend, () => Thread.Sleep(20));
            var turns = new[] { new ChatTurn("user", "核实代码") };
            var progress = new System.Collections.Generic.List<string>();
            int calls = 0;
            var answer = reader.Complete(turns, input => new ChatOutcome { Ok = true, Text = ++calls == 1
                ? "[[DSH_READ]]核实定义[[/DSH_READ]]" : input[input.Length-1].Content.Contains("chapter.cs:41") ? "已核实" : "" },
                true, null, progress.Add);
            Check(answer.Ok && answer.Text == "已核实" && progress.Exists(s => s.StartsWith("Codex 已完成")), "source Q&A waits for Codex evidence");
            string error;
            Check(LocalRepository.Save(settings, out error), "isolated source mapping saved");
            var graph = new DomainGraph { Id = "source-fixture", Title = "Source" };
            graph.Nodes.Add(new DomainNode { Id = "focus", Title = "Focus", Sources = SourceUrl });
            int polls = 0;
            var snapshot = GraphReadingSnapshot.Create("slot", graph, new GraphReadingView { NodeId = "focus" }, "", backend, delegate
            {
                if (++polls == 245) { File.WriteAllText(Path.Combine(folder, "allow-source"), "ready"); }
                Thread.Sleep(3);
            });
            var log = new RepositoryExplanationLog { Focus = RepositoryLearning.ExplanationFocus, Model = CodexTask.Model };
            var slow = RepositoryExplanationReview.Generate(snapshot, new[] { new ChatTurn("user", "LONG_SOURCE_FIXTURE") },
                t => new ChatOutcome { Ok = true, Text = "已读源码。" },
                t => new ChatOutcome { Ok = true, Text = "{\"Questions\":[]}" }, log);
            Check(slow.Ok && polls >= 245 && log.ReviewStatus == "no_questions", "full Codex source study can finish beyond the interactive polling limit");
            calls = 0;
            var edit = reader.CompleteEdit(turns, input => new ChatOutcome { Ok = true, Text = ++calls == 1
                ? "{\"RequiresSource\":true,\"Question\":\"核实定义\"}" : input[input.Length-1].Content.Contains("chapter.cs") ? "已核实" : "" });
            Check(edit.Ok && edit.Text == "已核实" && calls == 2, "graph edit receives pinned Codex evidence");
        }

        private static void Check(bool ok, string name)
        {
            if (!ok) { throw new Exception(name); }
            Console.WriteLine("PASS task backend: " + name);
        }

        private static DshJob Finish(TaskBackend backend, DshJob job)
        {
            var clock = Stopwatch.StartNew();
            while (job.Busy && clock.ElapsedMilliseconds < 8000)
            {
                Thread.Sleep(20);
                job = backend.Poll(job.Id);
            }
            return job;
        }

        private static void CheckWorkbench(string folder)
        {
            var state = new PetState { UseCodex = true, CodexWorkspace = folder };
            var scheduler = new GraphAiCreationTests.QueueScheduler();
            using (var desk = new DshWorkbench(state, scheduler, false))
            {
                desk.TestConnection();
                scheduler.Run();
                Check(desk.LastConnection.Contains("Codex") && desk.LastConnection.Contains(folder), "workbench checks selected provider");
                Check(desk.Start("任务入口", "workspace-write", "手动委托"), "workbench accepts the configured provider");
                state.UseCodex = false;
                desk.BackendChanged();
                WaitForWorkbench(desk, scheduler);
                Check(desk.Current.Status == "done" && desk.History.Length == 1 &&
                    desk.Current.Text.Contains("chapter.cs:41"), "workbench delivers captured Codex job after switch to DSH");
                state.DshEnabled = false;
                Check(!desk.Start("关闭的委托", "workspace-write", "测试"), "workbench enable gate retained");
            }
        }

        private static void CheckDelegation(string folder)
        {
            var state = new PetState { UseCodex = true, CodexWorkspace = folder, AiChat = false };
            var scheduler = new GraphAiCreationTests.QueueScheduler();
            var manager = new PluginManager(folder, AppDomain.CurrentDomain.BaseDirectory, false);
            Check(manager.Change("dsh", "install"), "isolated workbench plugin installed");
            bool consent = false;
            using (var services = new PetServices(state, scheduler, new PetFeedback(delegate {}, delegate {}, delegate {}),
                text => consent, folder, false, new SystemClock(), request => new AutonomyPlan { Type = "dsh", Task = "创建实验笔记" }))
            {
                var propose = typeof(ChatService).GetMethod("HandleDshProposal", BindingFlags.Instance | BindingFlags.NonPublic);
                propose.Invoke(services.Conversation, new object[] { "测试提案" });
                Check(services.Dsh.Current == null, "declined chat proposal creates no job");
                consent = true;
                propose.Invoke(services.Conversation, new object[] { "测试提案" });
                WaitForWorkbench(services.Dsh, scheduler);
                Check(services.Dsh.Current.Status == "done" && services.Conversation.LastHint.Contains("工具 1 次"), "confirmed chat proposal returns Codex result");
                state.AutoLifeDsh = true;
                state.DshAutoRun = true;
                services.Autonomy.RunNow();
                WaitForWorkbench(services.Dsh, scheduler);
                Check(!services.Autonomy.Running && services.Autonomy.LastType == "dsh" && services.Dsh.Current.Status == "done" &&
                    File.ReadAllText(Path.Combine(folder, "prompt.txt")).Contains("autonomy/"), "autonomous experiment returns through workbench");
            }
        }

        private static void WaitForWorkbench(DshWorkbench desk, GraphAiCreationTests.QueueScheduler scheduler)
        {
            scheduler.Run();
            var poll = typeof(DshWorkbench).GetMethod("Poll", BindingFlags.Instance | BindingFlags.NonPublic);
            var clock = Stopwatch.StartNew();
            while (desk.Busy && clock.ElapsedMilliseconds < 5000)
            {
                poll.Invoke(desk, null);
                scheduler.Run();
                Thread.Sleep(20);
            }
        }

        public static void Run(string root)
        {
            string folder = Path.Combine(root, "后端 测试");
            Directory.CreateDirectory(folder);
            File.Copy(Assembly.GetExecutingAssembly().Location, Path.Combine(folder, "codex.exe"));
            File.Copy(typeof(PetState).Assembly.Location, Path.Combine(folder, "ElymsPet.exe"));
            string previousFolder = Storage.Folder;
            Storage.Folder = folder;
            string oldPath = Environment.GetEnvironmentVariable("PATH");
            try
            {
                Environment.SetEnvironmentVariable("PATH", folder + ";" + oldPath);
                var state = GraphEditing.Parse<PetState>("{\"Schema\":8}");
                Check(new TaskBackend(state).Name == "DSH", "old settings use DSH");
                state = new PetState();
                state.UseCodex = true;
                state.DshEnabled = true;
                state.CodexWorkspace = folder;
                var backend = new TaskBackend(GraphEditing.Parse<PetState>(GraphEditing.Json(state.Snapshot())));
                Check(backend.UsesCodex && backend.Health().Ok, "settings survive serialization and login check");
                Check(Persona.SystemPrompt(state, DateTime.Now, "", DshApi.PromptContext(state)).Contains("[[DSH_TASK]]"), "Codex chat delegation advertises the supported marker");
                backend.PrepareOpen()();
                Check(SpinWait.SpinUntil(() => File.Exists(Path.Combine(folder, "opened")), 5000), "open launches the selected workspace");
                Check(backend.Start("invalid", "workspace", "", null).Status == "error" &&
                    !File.Exists(Path.Combine(folder, "prompt.txt")), "invalid permission rejected before CLI launch");
                var queued = backend.Start("只读核实");
                state.UseCodex = false;
                var result = Finish(backend, queued);
                Check(result.Status == "done" && result.Tools == 1 && result.Text == "已核实 chapter.cs:41" &&
                    result.SessionId == "fixture-session", "in-flight source evidence returned by original backend");
                Check(File.ReadAllText(Path.Combine(folder, "prompt.txt")).Contains("只读核实"), "Chinese task survives stdin");
                foreach (string permission in new[] { "read-only", "workspace-write", "danger-full-access" })
                {
                    var manifest = permission == "read-only" ? null : DshKnowledgeManifest.Create(new ArchiveSlot { Id = "fixture", Name = "探针" });
                    Directory.CreateDirectory(manifest == null ? folder : manifest.root);
                    result = Finish(backend, backend.Start("验证委托", permission, "测试", manifest));
                    string[] args = File.ReadAllLines(Path.Combine(folder, "arguments.txt"));
                    Check(result.Status == "done" && args[Array.IndexOf(args, "-s") + 1] == permission &&
                        args[Array.IndexOf(args, "-m") + 1] == CodexTask.Model, "CLI receives explicit " + permission);
                    Check((Array.IndexOf(args, "--add-dir") >= 0) == (permission == "workspace-write"), "scoped knowledge write access");
                    if (manifest != null) { Check(File.ReadAllText(Path.Combine(folder, "prompt.txt")).Contains("GRAPH_EDIT.md"), "graph edit handoff"); }
                }
                CheckWorkbench(folder);
                CheckDelegation(folder);
                CheckSourceTasks(folder);
                CheckExplanationWriter(folder);
                result = Finish(backend, backend.Start("INCOMPLETE_FIXTURE"));
                Check(result.Status == "error" && result.Text.Length == 0, "partial turn cannot publish output");
                queued = backend.Start("WAIT_FIXTURE");
                Check(SpinWait.SpinUntil(() => backend.Poll(queued.Id).Tools == 1, 5000), "long-running task reports progress");
                Check(backend.Start("another").Status == "error" && !backend.Cancel("wrong-id"), "busy slot and job identity");
                Check(backend.Cancel(queued.Id) && Finish(backend, queued).Status == "cancelled", "cancel terminates active CLI");
                Check(Finish(backend, backend.Start("再次执行")).Status == "done", "slot released after cancellation");
            }
            finally { Storage.Folder = previousFolder; Environment.SetEnvironmentVariable("PATH", oldPath); }
        }
    }
}
