using System;
using System.Collections.Generic;
using System.Text;

namespace ElymsPet {
 public enum ChatSpeaker { User, Elyms, Notice }

 public sealed class ChatLine {
  public readonly ChatSpeaker Speaker;
  public readonly string Text;
  public readonly DateTime Time;
  public readonly string Meta;
  internal GraphReadingSnapshot Reading;
  public ChatLine(ChatSpeaker speaker,string text,string meta) {
   Speaker=speaker;Text=text??"";Time=DateTime.Now;Meta=meta??"";
  }
  public ChatLine(ChatSpeaker speaker,string text,string meta,DateTime time) {
   Speaker=speaker;Text=text??"";Time=time;Meta=meta??"";
  }
 }

 public static class ChatText {
  public static string Clip(string text,int max) {
   text=(text??"").Trim();
   if(text.Length<=max) return text;
   return text.Substring(0,max)+"…";
  }
  public static int SecondsFor(string text) {
   return Math.Max(8,Math.Min(30,(text??"").Length/4));
  }
 }

 /// <summary>一段共享的对话：陪伴面板和浮动输入框都读写这里，保证两窗口看到同一段聊天。</summary>
 public sealed class ChatService : IDisposable {
  public const int MaxInputChars=4000;
  public string LastUserInput {get;private set;}
  public string LiveReply="";
  public string ActivityLabel {get{return LiveReply.Length>0?"正在回复…\n"+LiveReply:LastHint;}}
  public ArchiveService Graphs;
  GraphReadingSnapshot graphReading;
  readonly PetState state;
  readonly WorkScope work;
  readonly IWorkScheduler sourceScheduler;
  readonly DshWorkbench dsh;
  readonly BiliService bili;
  readonly MemoryService memory;
  readonly ChatSession session;
  readonly Func<string> profileDigest;
  readonly Func<string,string> retrieveProfile;
  readonly Func<string, bool> confirmDsh;
  readonly PetFeedback feedback;
  readonly IClock clock;
  readonly List<ChatLine> lines=new List<ChatLine>();
  bool busy;
  bool ownsGraphEdit;
  ChatLine lastUserLine;
  int replyGeneration;
  bool sourceReadingAnnounced;
  string pendingBiliUser="";
  public string LastHint="在这里哦。想聊些什么？";
  public string LastMeta="待命";
  sealed class WebRun {
   public string User="";
   public string Memory="";
   public string Initial="";
   public string Intent="";
   public bool Fetch;
   public string Evidence="";
   public List<WebSource> Seen=new List<WebSource>();
   public int Sources;
   public int Steps;
   public double Seconds;
   public int CompletionTokens;
   public bool Announced;
  }
  public event Action<ChatLine> LineAdded;
  public event Action Changed;
  public event Action Cleared;
  public ChatService(PetState state, IWorkScheduler scheduler, DshWorkbench dsh, BiliService bili,
   MemoryService memory, ChatSession session, Func<string> profileDigest, PetFeedback feedback,
   Func<string, bool> confirmDsh, IClock clock, bool preview, Func<string,string> retrieveProfile=null) {
   this.state=state; this.dsh=dsh; this.bili=bili; this.memory=memory; this.session=session;
   sourceScheduler=scheduler;
   this.retrieveProfile=retrieveProfile;this.profileDigest=profileDigest; this.feedback=feedback; this.confirmDsh=confirmDsh; this.clock=clock;
   work=new WorkScope(scheduler,OnFailure,!preview);
   session.Load();
   ChatTurn[] history=session.History;
   for(int i=0;i<history.Length;i++) {
    lines.Add(new ChatLine(history[i].Role=="assistant"?ChatSpeaker.Elyms:ChatSpeaker.User,history[i].Content,"历史上下文"));
    if(history[i].Role=="user"){lastUserLine=lines[lines.Count-1];LastUserInput=lastUserLine.Text;}
   }
   while(lines.Count>200)lines.RemoveAt(0);
   dsh.Finished+=OnDshFinished;
   bili.Finished+=OnBiliFinished;
  }
  public bool Busy {get {return busy;}}
  public bool CanStop {get{return busy;}}
  public bool CanResend {get{return !work.IsDisposed&&lastUserLine!=null;}}
  public void Stop(){
   if(!CanStop)return;replyGeneration++;work.CancelPending();
   if(pendingBiliUser.Length>0)bili.CancelChatBrowse();pendingBiliUser="";
   if(ownsGraphEdit&&Graphs!=null)Graphs.CancelGraphAi();ownsGraphEdit=false;
   busy=false;LiveReply="";LastHint="已停止本次回复，可以重发消息。";LastMeta="已停止";
   Add(new ChatLine(ChatSpeaker.Notice,LastHint,""));
  }
  public void ResendLast(){if(CanResend)Resend(lastUserLine);}
  public void Resend(ChatLine line){if(work.IsDisposed||line==null||line.Speaker!=ChatSpeaker.User||!lines.Contains(line))return;if(busy)Stop();SendCore(line.Text,line.Reading);}
  public int ContextTokens {get {return session.ContextTokens;}}
  public int ContextLimit {get {return session.ContextLimit;}}
  public string ContextLabel {
   get {return "上下文 "+ContextTokens.ToString("N0")+" / 1,000,000 tokens · "+(session.LastError.Length==0?"已持久化":"保存失败，请检查数据文件夹");}
  }
  public ChatTurn[] RecentTurns(int count) {return session.Recent(count);}
  public string RecentContext(int count) {
   ChatTurn[] list=session.Recent(count);
   var text=new StringBuilder();
   for(int i=0;i<list.Length;i++) {
    text.Append(list[i].Role=="assistant"?"曳尔沐：":"对方：");
    text.Append(ChatText.Clip(list[i].Content,300)).Append("\n");
   }
   return text.ToString();
  }
  public ChatLine[] Lines {get {return lines.ToArray();}}
  public void Send(string raw) {
   SendCore(raw,null);
  }
  void SendCore(string raw,GraphReadingSnapshot originalReading) {
   if(work.IsDisposed)return;
   if(busy) {Add(new ChatLine(ChatSpeaker.Notice,"正在等曳尔沐回复，这句话稍后再发吧。",""));return;}
   string text=(raw??"").Trim();
   if(text.Length==0) return;
   if(text.Length>MaxInputChars) {LastHint="内容超过 4000 字，请分段发送；原文未发送。";Raise();return;}
   LastUserInput=text;replyGeneration++;LiveReply="";
   feedback.Wake();
   lastUserLine=new ChatLine(ChatSpeaker.User,text,""){Reading=originalReading};Add(lastUserLine);
   ApiKey.State key=ApiKey.Resolve(state);
   if(!state.AiChat) {Offline(text,"在线 AI 已关闭，这次先用离线对白陪你。");return;}
   if(!key.Configured) {Offline(text,"还没有配置 API Key。在「设置」里接入 DeepSeek，就能在线聊天。");return;}
   graphReading=originalReading??(Graphs==null?null:Graphs.CaptureGraphReading(text));lastUserLine.Reading=graphReading;
   sourceReadingAnnounced=false;
   string memoryContext=memory.Recall(text);
   string biliQuery;
   if(TryBiliCommand(text,out biliQuery)) {
    busy=true;pendingBiliUser=text;LastHint="正在B站逛逛…";LastMeta=LastHint;
    Add(new ChatLine(ChatSpeaker.Notice,biliQuery.Length>0?"我去B站逛逛「"+WebTask.Clip(biliQuery,36)+"」…":"我去B站随便逛逛，看看能刷到什么…",""));
    if(!bili.Browse(biliQuery,true)) {
     busy=false;pendingBiliUser="";
     Add(new ChatLine(ChatSpeaker.Notice,PluginAccess.Enabled(state,"bili")?"B站这一趟还没结束，等它逛完再试。":"请先到圆盘的＋入口进入插件页，安装并启用 B站插件。",""));
    }
    Raise();
    return;
   }
   string command;bool commandFetch;
   if(TryWebCommand(text,out command,out commandFetch)) {
    if(!state.WebEnabled) {Offline(text,"联网搜索在设置里关闭了；到「设置 → AI 对话」打开后，我就能帮你查。");return;}
    busy=true;LastHint=commandFetch?"正在读取网页…":"正在联网搜索…";LastMeta=LastHint;Raise();
    var run=new WebRun {User=text,Memory=memoryContext,Intent=command,Fetch=commandFetch};
    RunWebStep(run);
    return;
   }
   bool autoFetch;string autoValue;
   if(state.WebEnabled&&WebApi.NeedsFreshInfo(text,out autoFetch,out autoValue)) {
    busy=true;LastHint=autoFetch?"正在读取网页…":"正在联网搜索…";LastMeta=LastHint;Raise();
    Add(new ChatLine(ChatSpeaker.Notice,autoFetch?"这句话提到一个网页，我先读取正文再回答。":"这句话可能需要最新信息，我先联网查一下。",""));
    var autoRun=new WebRun {User=text,Memory=memoryContext,Intent=autoValue,Fetch=autoFetch,Announced=true};
    RunWebStep(autoRun);
    return;
   }
   ChatTurn[] turns=BuildTurns(text,memoryContext,"");
   string baseUrl=state.ApiBase,model=state.ApiModel;
   // 聊天固定开启思考；不再依赖旧设置里的“深度思考”开关。
   busy=true;LastHint="正在接通 DeepSeek，先想一想…";LastMeta=LastHint;Raise();
   feedback.Act(6,"正在想一想，稍等一下…",20);
   int timeout=session.ContextTokens>100000?120:45;
   var reading=graphReading;int replyTicket=replyGeneration;
   work.Run(delegate {
    Action<string> partial=reading==null?(Action<string>)(value=>{string visible=VisiblePartial(value);sourceScheduler.Post(delegate{if(!work.IsDisposed&&busy&&replyTicket==replyGeneration&&visible.Length>0){LiveReply=visible;LastHint="正在回复…";Raise();}});}):null;
    Func<ChatTurn[],ChatOutcome> complete=input=>DeepSeek.Complete(key.Key,baseUrl,model,true,input,timeout,4096,0.3,"low",4000,partial);
    return reading==null?complete(turns):reading.Complete(turns,complete,state.DshEnabled&&PluginAccess.Enabled(state,"dsh"),()=>work.IsDisposed||replyTicket!=replyGeneration,message=>ReportSourceProgressFor(replyTicket,message));
   },delegate(ChatOutcome outcome) {Finish(text,outcome,memoryContext);});
  }
  public static string VisiblePartial(string text){text=text??"";int marker=text.IndexOf("[[",StringComparison.Ordinal);if(marker>=0)text=text.Substring(0,marker);else if(text.EndsWith("[",StringComparison.Ordinal))text=text.Substring(0,text.Length-1);return ChatText.Clip(text,4000);}
  static bool TryWebCommand(string text,out string value,out bool fetch) {
   value="";fetch=false;
   string t=(text??"").Trim();
   string[] search={"/搜索 ","/搜 ","/search "};
   string[] read={"/读取 ","/读 ","/fetch "};
   for(int i=0;i<search.Length;i++) if(t.StartsWith(search[i],StringComparison.OrdinalIgnoreCase)) {value=t.Substring(search[i].Length).Trim();return value.Length>0;}
   for(int i=0;i<read.Length;i++) if(t.StartsWith(read[i],StringComparison.OrdinalIgnoreCase)) {value=t.Substring(read[i].Length).Trim();fetch=true;return value.Length>0;}
   return false;
  }
  static bool TryBiliCommand(string text,out string query) {
   query="";
   string t=(text??"").Trim();
   string[] prefixes={"/逛b站","/b站","/bili"};
   for(int i=0;i<prefixes.Length;i++) {
    if(t.StartsWith(prefixes[i],StringComparison.OrdinalIgnoreCase)) {
     query=t.Substring(prefixes[i].Length).Trim();
     return true;
    }
   }
   string lower=t.ToLowerInvariant();
   string[] cues={"去b站逛逛","逛逛b站","看看b站","去b站看看","b站有什么好看","b站有什么有意思"};
   for(int i=0;i<cues.Length;i++) if(lower.IndexOf(cues[i],StringComparison.Ordinal)>=0) {query="";return true;}
   return false;
  }
  void OnBiliFinished(BiliBrowseResult result) {
   if(result==null||!result.FromChat||pendingBiliUser.Length==0)return;
   busy=false;
   if(!result.Ok) {
    Add(new ChatLine(ChatSpeaker.Notice,"B站没有逛成："+ChatText.Clip(result.Error,180),""));
    string fallback="这次没能在B站逛下去。等网络或B站风控缓一缓，再让我去试试。";
    session.Remember(pendingBiliUser,fallback);
    Add(new ChatLine(ChatSpeaker.Elyms,fallback,"B站 · 未完成"));
    LastHint="B站没有逛成";LastMeta=LastHint;
    pendingBiliUser="";
    Raise();
    return;
   }
   string meta="B站 · "+result.Seconds.ToString("0.0")+"s · 评论 "+result.Comments.Length+" 条";
   Add(new ChatLine(ChatSpeaker.Notice,"B站逛完了 · 刷到 "+result.Videos.Length+" 个视频 · "+result.Seconds.ToString("0.0")+"s",""));
   Add(new ChatLine(ChatSpeaker.Elyms,result.Summary,meta));
   if(result.Selected!=null) Add(new ChatLine(ChatSpeaker.Notice,"她停在这里：\n"+result.Selected.Title+"\n"+result.Selected.Url,""));
   session.Remember(pendingBiliUser,result.Summary);
   LastHint=meta;LastMeta=meta;
   feedback.Act(6,ChatText.Clip(result.Summary,120),ChatText.SecondsFor(result.Summary));
   pendingBiliUser="";
   Raise();
  }
  public void Clear() {
   if(busy) {Add(new ChatLine(ChatSpeaker.Notice,"等这次回复回来，再清空对话吧。",""));return;}
   session.Clear();lines.Clear();lastUserLine=null;LastUserInput=null;graphReading=null;
   LastHint="对话记忆已经清空。";LastMeta="已清空";
   if(Cleared!=null)Cleared();
   Raise();
  }
  public void SeedPreview(string user,string reply) {
   Add(new ChatLine(ChatSpeaker.User,user,""));
   Add(new ChatLine(ChatSpeaker.Elyms,reply,"DeepSeek · 1.1s · 27 tokens"));
   LastHint="DeepSeek V4.1 Flash · 1.1s · 27 tokens";LastMeta=LastHint;
  }
  /// <summary>自主时间里由她主动发起的一段话，进入共享对话和长期上下文。</summary>
  public void AddAutonomous(string text,string meta) {
   text=(text??"").Trim();
   if(text.Length==0)return;
   Add(new ChatLine(ChatSpeaker.Elyms,text,meta??"自主活动"));
   session.RememberAssistant(text);
   LastHint=meta??"自主活动";LastMeta=LastHint;
   feedback.Act(6,ChatText.Clip(text,120),ChatText.SecondsFor(text));
   Raise();
  }
  public void AddAutonomyNotice(string text) {
   if(!string.IsNullOrEmpty(text)) Add(new ChatLine(ChatSpeaker.Notice,text,""));
  }
  void Finish(string user,ChatOutcome outcome,string memoryContext) {
   LiveReply="";
   if(outcome==null||!outcome.Ok) {Offline(user,outcome==null?"这次没有收到回复。":outcome.Error);return;}
   string reply=outcome.Text;
   string dshTask=DshTask.Extract(ref reply);
   WebIntent web=WebTask.Extract(ref reply);
   MemoryItem[] memories=MemoryMarkers.Extract(ref reply);
   if(HandleGraphEdit(user,ref reply,outcome.Truncated))return;
   int remembered=(memory==null||memories.Length==0)?0:memory.Remember(memories);
   if(web.Present&&dshTask.Length==0) {
    if(state.WebEnabled) {
     if(reply.Length>0) Add(new ChatLine(ChatSpeaker.Elyms,reply,"DeepSeek · 准备联网…"));
     var run=new WebRun {User=user,Memory=memoryContext,Initial=reply,Intent=web.Value,Fetch=web.Fetch};
     run.Seconds=outcome.Seconds;run.CompletionTokens=outcome.CompletionTokens;
     RunWebStep(run);
     return;
    }
    Add(new ChatLine(ChatSpeaker.Notice,"联网搜索在设置里关闭了，这次先不查网页。",""));
   }
   busy=false;
   if(reply.Length==0)reply=remembered>0?"嗯，这件事我记下了。":(dshTask.Length>0?"好，我把这件事放到 任务工作台，等你确认。":(web.Present?"联网搜索关闭了，这次没有查到网页资料。":outcome.Text));
   session.Remember(user,reply);
   string meta="DeepSeek · "+outcome.Seconds.ToString("0.0")+"s · "+outcome.CompletionTokens+" tokens";
   Add(new ChatLine(ChatSpeaker.Elyms,reply,meta));
   if(remembered>0) Add(new ChatLine(ChatSpeaker.Notice,"记住了一条："+MemoryStore.Summarize(memories),""));
   LastHint=meta;LastMeta=meta;
   feedback.Act(6,ChatText.Clip(reply,120),ChatText.SecondsFor(reply));
   if(dshTask.Length>0)HandleDshProposal(dshTask);
   Raise();
  }
  void Offline(string user,string hint) {
   busy=false;
   string local=Dialogue.Reply(user);
   session.Remember(user,local);
   Add(new ChatLine(ChatSpeaker.Notice,hint,""));
   Add(new ChatLine(ChatSpeaker.Elyms,local,"离线对白"));
   LastHint=hint;LastMeta="离线对白";
   feedback.Act(6,ChatText.Clip(local,120),ChatText.SecondsFor(local));
   Raise();
  }
  void RunWebStep(WebRun run) {
   run.Steps++;
   string action=run.Fetch?"正在读取网页…":"正在联网搜索…";
   LastHint=action;LastMeta=action;
   if(!run.Announced) {
    run.Announced=true;
    Add(new ChatLine(ChatSpeaker.Notice,run.Fetch?"正在读取网页资料，稍等一下…":"正在联网搜索「"+WebTask.Clip(run.Intent,40)+"」，稍等一下…",""));
   }
   Raise();
   feedback.Act(6,run.Fetch?"正在打开网页取资料…":"正在联网找资料…",25);
   string key=ApiKey.Resolve(state).Key,baseUrl=state.ApiBase;
   string intent=run.Intent;bool fetch=run.Fetch;bool needContent=state.WebNeedContent;
   work.Run(delegate {
    return fetch?WebApi.Fetch(key,baseUrl,intent,30):WebApi.Search(key,baseUrl,intent,5,needContent,30);
   },delegate(WebOutcome outcome) {OnWebOutcome(run,outcome);});
  }
  void OnWebOutcome(WebRun run,WebOutcome outcome) {
   if(outcome==null||!outcome.Ok) {FailWeb(run,outcome==null?"没有收到联网结果。":outcome.Error);return;}
   if(outcome.SourceCount==0) {FailWeb(run,"没有找到相关网页。");return;}
   run.Seconds+=outcome.Seconds;
   run.Sources+=outcome.SourceCount;
   if(outcome.Kind==WebKind.Fetch) run.Seen.Add(new WebSource{title=outcome.Title,url=outcome.Url});
   else if(outcome.Results!=null) run.Seen.AddRange(outcome.Results);
   run.Evidence+=WebApi.ModelEvidence(run.Intent,outcome);
   Add(new ChatLine(ChatSpeaker.Notice,outcome.Kind==WebKind.Fetch?"已读取网页正文 · "+outcome.AttachmentStatus+" 正在整理…":"已取回 "+outcome.SourceCount+" 条公开网页资料 · 正在整理…",""));
   ChatTurn[] turns=BuildTurns(run.User,run.Memory,run.Evidence);
   string key=ApiKey.Resolve(state).Key,baseUrl=state.ApiBase,model=state.ApiModel;
   LastHint="正在整理联网结果…";LastMeta=LastHint;Raise();
   feedback.Act(6,"资料拿到了，我来整理一下…",25);
   var reading=graphReading;int replyTicket=replyGeneration;
   work.Run(delegate {
    Func<ChatTurn[],ChatOutcome> complete=input=>WebAnswerCompletion.Complete(new ArchiveApi(),key,baseUrl,model,input);
    return reading==null?complete(turns):reading.Complete(turns,complete,state.DshEnabled&&PluginAccess.Enabled(state,"dsh"),()=>work.IsDisposed||replyTicket!=replyGeneration,message=>ReportSourceProgressFor(replyTicket,message));
   },delegate(ChatOutcome outcome2) {FinishWeb(run,outcome2);});
  }
  void FinishWeb(WebRun run,ChatOutcome outcome) {
   if(outcome==null||!outcome.Ok) {FailWeb(run,outcome==null?"这次没有整理出回答。":outcome.Error);return;}
   if(outcome.Truncated){FailWeb(run,"资料已读取，但回答未完整结束，请重试整理。");return;}
   run.Seconds+=outcome.Seconds;run.CompletionTokens+=outcome.CompletionTokens;
   string reply=outcome.Text;
   DshTask.Extract(ref reply);
   WebIntent next=WebTask.Extract(ref reply);
   MemoryItem[] memories=MemoryMarkers.Extract(ref reply);
   if(HandleGraphEdit(run.User,ref reply,outcome.Truncated))return;
   if(memories.Length>0&&memory!=null)memory.Remember(memories);
   if(next.Present&&run.Steps<2&&state.WebEnabled) {
    run.Intent=next.Value;run.Fetch=next.Fetch;
    Add(new ChatLine(ChatSpeaker.Notice,next.Fetch?"再读取一个网页核对一下…":"再补查一条资料…",""));
    RunWebStep(run);
    return;
   }
   busy=false;
   if(reply.Length==0)reply="资料已经取回，但这次没能整理成回答。可以到「联网」页打开原始网页看看。";
   session.Remember(run.User,reply);
   AddWebSources(run,reply);
   string meta="DeepSeek + 联网 · "+run.Seconds.ToString("0.0")+"s · 检索 "+run.Sources+" 条";
   Add(new ChatLine(ChatSpeaker.Elyms,reply,meta));
   LastHint=meta;LastMeta=meta;
   feedback.Act(6,ChatText.Clip(reply,120),ChatText.SecondsFor(reply));
   Raise();
  }
  void AddWebSources(WebRun run,string reply) {
   if(run.Seen.Count==0)return;
   string text="";int count=0;
   for(int i=0;i<run.Seen.Count&&count<3;i++) {
    WebSource source=run.Seen[i];
    if(string.IsNullOrEmpty(source.url))continue;
    if(reply.IndexOf(source.url,StringComparison.OrdinalIgnoreCase)>=0)continue;
    text+=(text.Length>0?"\n":"")+"· "+ChatText.Clip(source.title,42)+"\n"+source.url;
    count++;
   }
   if(text.Length>0) Add(new ChatLine(ChatSpeaker.Notice,"参考资料：\n"+text,""));
  }
  void FailWeb(WebRun run,string error) {
   busy=false;
   Add(new ChatLine(ChatSpeaker.Notice,"联网没有完成："+ChatText.Clip(error,180),""));
   string fallback=(run.Initial??"").Trim();
   if(fallback.Length==0) {
    fallback="这次没有查到可用的资料。可以换个关键词，或者稍后再试。";
    Add(new ChatLine(ChatSpeaker.Elyms,fallback,"联网未完成"));
   }
   session.Remember(run.User,fallback);
   LastHint="联网没有完成";LastMeta="联网未完成";
   feedback.Act(6,"这次联网没有接通，稍后再试试。",6);
   Raise();
  }
  void HandleDshProposal(string task) {
   task=(task??"").Trim();
   if(task.Length==0)return;
   if(!state.DshEnabled) {Add(new ChatLine(ChatSpeaker.Notice,"工作台委托在设置里关闭了，这次先不实际动手。",""));return;}
   string permission=state.DshFullAccess?"danger-full-access":"workspace-write";
   bool run=state.DshAutoRun;
   if(!run) {
    string warning=permission=="danger-full-access"?"所选后端会获得完整访问权限，可以执行命令、修改工作区。":"所选后端会在工作区里读写文件。";
    string message="曳尔沐想把这件事交给 "+dsh.BackendName+"：\n\n"+DshTask.Clip(task,600)+"\n\n"+warning+"\n现在执行吗？";
    run=confirmDsh(message);
   }
   if(!run) {Add(new ChatLine(ChatSpeaker.Notice,"好，先不做。想执行时可以在「任务工作台」里手动提交。",""));return;}
   string title="曳尔沐 · "+DshTask.Clip(task.Replace("\r"," ").Replace("\n"," "),28);
   if(dsh.Start(task,permission,title)) {
    Add(new ChatLine(ChatSpeaker.Notice,"已交给任务工作台（"+(permission=="danger-full-access"?"完整访问":"工作区可写")+"），完成后我把结果带回来。",""));
    LastHint="工作台任务已提交，等待结果…";LastMeta=LastHint;Raise();
    feedback.Say("正在把这件事交给工作台…",8);
   } else {
    Add(new ChatLine(ChatSpeaker.Notice,"没能交给工作台："+(dsh.Current==null?"工作台未就绪":dsh.Current.Error),""));
   }
  }
  void OnDshFinished(DshJob job) {
   if(job==null)return;
   if(job.Status=="done") {
    string text=(job.Text??"").Trim();
    if(text.Length==0)text=string.IsNullOrEmpty(job.Note)?"工作台已结束，但没有返回文字总结。":job.Note;
    string meta="工作台 · "+job.Seconds.ToString("0.0")+"s · 工具 "+job.Tools+" 次";
    Add(new ChatLine(ChatSpeaker.Notice,"工作台任务完成 · "+job.Seconds.ToString("0.0")+"s · 工具 "+job.Tools+" 次",""));
    Add(new ChatLine(ChatSpeaker.Elyms,DshTask.Clip(text,1200),meta));
    session.Remember("（工作台任务）"+job.Task,"（工作台结果）"+DshTask.Clip(text,1500));
    feedback.Act(6,DshTask.Clip(text,120),ChatText.SecondsFor(text));
    LastHint=meta;LastMeta=meta;
   } else if(job.Status=="cancelled") {
    Add(new ChatLine(ChatSpeaker.Notice,"工作台任务已取消。",""));
    LastHint="工作台任务已取消";LastMeta=LastHint;
   } else {
    Add(new ChatLine(ChatSpeaker.Notice,"工作台任务没有完成："+(string.IsNullOrEmpty(job.Error)?"未知错误":job.Error),""));
    LastHint="工作台任务没有完成";LastMeta=LastHint;
   }
   Raise();
  }
  void Add(ChatLine line) {
   lines.Add(line);
   if(lines.Count>200)lines.RemoveAt(0);
   if(LineAdded!=null)LineAdded(line);
   Raise();
  }
  void ReportSourceProgress(string message){ReportSourceProgressFor(replyGeneration,message);}
  void ReportSourceProgressFor(int ticket,string message){sourceScheduler.Post(delegate{if(work.IsDisposed||!busy||ticket!=replyGeneration)return;
   if(!sourceReadingAnnounced){sourceReadingAnnounced=true;feedback.Act(6,"我在思考，正让 "+(message.StartsWith("Codex",StringComparison.Ordinal)?"Codex":"DSH")+" 查阅本地源码…",20);}
   else if(message.Contains("已完成源码阅读")&&!LastHint.Contains("已完成源码阅读"))feedback.Act(6,"代码查到了，我来整理回答…",12);
   LastHint=message;LastMeta=message;Raise();});}
  ChatTurn[] BuildTurns(string user,string recalled,string evidence) {
   var turns=session.Build(new ConversationRequest(state,user,retrieveProfile==null?profileDigest():retrieveProfile(user),dsh.PromptContext(),WebApi.PromptContext(state),recalled,evidence,clock.Now));
   if(state.Plugins!=null)turns[0]=new ChatTurn("system",turns[0].Content+"\n插件可用性：存档="+PluginAccess.Enabled(state,"archive")+"，图谱="+PluginAccess.Enabled(state,"graph")+"，B站="+PluginAccess.Enabled(state,"bili")+"，DSH="+PluginAccess.Enabled(state,"dsh")+"。不可用时提示点击圆盘＋进入插件页安装并重启，不声称已执行。\n");
   if(graphReading!=null)turns[0]=new ChatTurn("system",turns[0].Content+"\n"+graphReading.Text+SourceResearch.AnswerRules+"\n用户要求新增或修改图谱模块、子模块、模块层级与归属、节点、等级、代码、关系时，可输出 [[GRAPH_EDIT]]具体编辑要求[[/GRAPH_EDIT]]，由本机图谱编辑器执行并返回实际保存结果。不要提前声称保存成功。只读问答不输出，不能编造来源、验证结果或弃用状态。图谱编辑、联网或 DSH 每次只请求一种；DSH_READ 是图谱问答的只读源码阅读通道，宿主自动等待实际结果后再回答。复杂仓库研究可委托 DSH_TASK，要求它读取随任务附带的 GRAPH_EDIT.md，按协议写 graph-edit.json 并核对结果；不可直接覆盖派生 graph.json。图谱编辑仅保存文本，不执行其中代码。");return turns;
  }
  bool HandleGraphEdit(string user,ref string reply,bool truncated){
   string task=GraphEditing.Extract(ref reply);if(task.Length==0)return false;
   if(Graphs==null||truncated){busy=false;Add(new ChatLine(ChatSpeaker.Notice,"图谱编辑未执行：接口不可用或回复未完整结束。",""));Raise();return true;}
   busy=true;Add(new ChatLine(ChatSpeaker.Notice,"曳尔沐正在整理并保存图谱修改…",""));
   int ticket=replyGeneration;ownsGraphEdit=!Graphs.Busy;
   Action<string> done=result=>{if(work.IsDisposed||ticket!=replyGeneration)return;ownsGraphEdit=false;busy=false;session.Remember(user,result);Add(new ChatLine(ChatSpeaker.Notice,result,"图谱编辑结果"));LastHint=result;Raise();};
   if(graphReading!=null&&graphReading.HasView){Graphs.EditGraphWithAi("用户原话："+user+"\n编辑意图："+task,graphReading,result=>done(result.Message));return true;}
   Graphs.EditGraphWithAi("用户原话："+user+"\n编辑意图："+task,done);return true;
  }
  void OnFailure(string error) {
   LiveReply="";
   busy=false; pendingBiliUser=""; LastHint=error; LastMeta="未完成";
   Add(new ChatLine(ChatSpeaker.Notice,error,""));
  }
  public void Dispose() {
   work.Dispose(); busy=false;
   dsh.Finished-=OnDshFinished; bili.Finished-=OnBiliFinished;
  }
  void Raise() {if(Changed!=null)Changed();}
 }
}
