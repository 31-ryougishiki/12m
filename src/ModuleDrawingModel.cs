using System;

namespace ElymsPet
{
    public sealed partial class ArchiveService
    {
        public bool IsDrawingPreview { get { return preview; } }
        public Func<ChatTurn[],ChatOutcome> ModuleArtist()
        {
            if(preview)throw new InvalidOperationException("预览模式不调用模型。");
            return ModuleDrawingModel.Create(state);
        }
    }

    public static class ModuleDrawingModel
    {
        public static Func<ChatTurn[],ChatOutcome> Create(PetState state)
        {
            if(!state.AiChat)throw new InvalidOperationException("请先启用在线 AI。");
            var key=ApiKey.Resolve(state);
            if(!key.Configured)throw new InvalidOperationException("请先配置模型密钥。");
            string url=state.ApiBase,model=state.ApiModel;
            return turns=>DeepSeek.Complete(key.Key,url,model,true,turns,240,16384,0.1,"low",32000);
        }
    }
}
