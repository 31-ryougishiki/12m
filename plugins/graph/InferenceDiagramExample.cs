using System.Collections.Generic;

namespace ElymsPet
{
    // 阅读示例仅在图解窗口中创建。并列模块的连线表述数据依赖。
    internal static class InferenceDiagramExample
    {
        public static DomainGraph Create()
        {
            var graph = new DomainGraph
            {
                Title = "解码器模型的一轮推理",
                Description = "以 Llama 风格的自回归解码器为例。连线表示数据流，一个解码块代表重复堆叠的各层。",
                Architecture = new RepositoryMap()
            };
            Module(graph, "input", null, "输入表示", "将 token 编码映射到模型的隐藏空间。", "embed");
            Module(graph, "block", null, "解码块", "每层先做因果自注意力，再做前馈变换，两处均有残差连接。");
            Module(graph, "attn", "block", "因果自注意力", "用当前位置的查询读取可见位置的值。", "qkv", "cache", "weights", "mix");
            Module(graph, "ff", "block", "残差与前馈", "保留残差通路，由门控前馈网络变换每个位置的表示。", "res", "mlp");
            Module(graph, "out", null, "输出与解码", "将最后一层的表示转换为下一 token 的选择。", "head", "sample");
            Node(graph,"embed","Token 嵌入","token ID","按 ID 查嵌入矩阵，取出对应向量。","每个位置的隐藏向量","model.py#L280");
            Node(graph,"qkv","Q、K、V 投影","本层的隐藏向量","先做 RMSNorm，再分别线性投影出 Q、K、V；对 Q、K 施加旋转位置编码。","包含位置信息的 Q、K，以及 V","model.py#L154-L160","model.py#L246");
            Node(graph,"cache","KV 缓存","本层的新 K、V 和当前位置","写入当前位置的 K、V，读取本轮可见的历史及当前 K、V，供注意力复用。","本层可读取的键和值","model.py#L165-L169");
            Node(graph,"weights","因果注意力权重","查询 Q、可见位置的 K 和因果约束","计算 QKᵀ / √d，遮蔽未来位置，再沿键的位置做 softmax。","每个查询对可见位置的注意力权重","model.py#L184-L187");
            Node(graph,"mix","聚合与输出投影","注意力权重和对应位置的 V","对值向量加权求和，拼接各查询头的结果并做输出投影。","注意力分支的输出","model.py#L188-L190");
            Node(graph,"res","注意力残差","块输入 x 和注意力分支输出 a","逐元素相加得到 h = x + a。","中间状态 h","model.py#L246");
            Node(graph,"mlp","门控前馈与残差","中间状态 h","归一化后分为门控和上投影两路，将 SiLU 门控结果与另一路逐元素相乘，下投影后加回 h。","本层输出，供下一层或最终归一化使用","model.py#L219","model.py#L247");
            Node(graph,"head","词表投影","最后一层隐藏状态","对隐藏状态做最终 RMSNorm，并将用于生成的位置投影到词表维度。","候选 token 的 logits","model.py#L300-L301");
            Node(graph,"sample","选择下一 token","logits 和解码策略","贪心解码选择最大值；采样按策略处理分布后抽取。遇到停止条件时结束。","下一个 token 或生成结束","generation.py#L179-L205");
            Edge(graph,"embed","qkv","隐藏向量"); Edge(graph,"embed","res","首层残差输入");
            Edge(graph,"qkv","cache","K、V"); Edge(graph,"qkv","weights","Q");
            Edge(graph,"cache","weights","可见 K"); Edge(graph,"cache","mix","可见 V");
            Edge(graph,"weights","mix","注意力权重"); Edge(graph,"mix","res","注意力输出");
            Edge(graph,"res","mlp","h"); Edge(graph,"mlp","head","最后一层输出");
            Edge(graph,"head","sample","logits"); Edge(graph,"sample","embed","继续解码时送入下一轮");
            return graph;
        }

        private static void Module(DomainGraph graph, string id, string parent, string title, string summary, params string[] nodes)
        {
            graph.Architecture.Modules.Add(new RepositoryModule { Id=id, ParentId=parent, Title=title,
                Repository="解码器", Summary=summary, Nodes=new List<string>(nodes) });
        }

        private static void Node(DomainGraph graph, string id, string title, string input, string operation, string output, params string[] locations)
        {
            graph.Nodes.Add(new DomainNode { Id=id, Title=title, Summary=operation,
                Approach="输入："+input+"\n计算："+operation+"\n输出："+output,
                Sources=string.Join("\n",System.Array.ConvertAll(locations,location =>
                    "https://github.com/meta-llama/llama3/blob/a0940f9cf7065d45bb6675660f80d305c041a754/llama/"+location)),
                Status="原理示意" });
        }

        private static void Edge(DomainGraph graph, string from, string to, string label)
        {
            graph.Edges.Add(new DomainEdge { From=from, To=to, Label=label, Evidence="解码器原理示意 · 数据流" });
        }
    }
}
