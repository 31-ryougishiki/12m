"""将同一份 PetServices 源码对应的三种输出生成离线对照页。"""

import hashlib
import json
import re
import tempfile
from html import escape
from pathlib import Path
from string import Template


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
OUTPUT = ROOT / "artifacts" / "code-visualization-comparison"
SOURCE = ROOT / "src" / "PetServices.cs"
# 固定人工样本，避免用某一种工具的结果给它自己评分。
SERVICE_FIELDS = {
    "Memory": "MemoryService",
    "Archive": "ArchiveService",
    "Dsh": "DshWorkbench",
    "Bili": "BiliService",
    "Conversation": "ChatService",
    "Autonomy": "AutonomyService",
}


def read_report(name):
    path = OUTPUT / name
    with path.open(encoding="utf-8-sig") as stream:
        return json.load(stream)


def anchor(line):
    return f'<a href="#L{line}">PetServices.cs 第 {line} 行</a>'


def render():
    mermaid = read_report("mermaid/result.json")
    ilspy = read_report("ilspy/summary.json")
    roslyn = read_report("roslyn/relations.json")
    source = SOURCE.read_bytes()
    digest = hashlib.sha256(source).hexdigest()
    hashes = {
        "Mermaid": mermaid["SourceSha256"],
        "ILSpy": ilspy["input"]["sourceSha256"],
        "Roslyn": roslyn["source"]["sha256"],
    }
    for tool, recorded in hashes.items():
        if recorded.lower() != digest:
            raise ValueError(f"{tool} 的输入版本与当前源码不同，请重新运行该方案。")
    lines = source.decode("utf-8-sig").splitlines()
    articles = []
    branches = []
    authored_branches = []
    member_rows = []
    mermaid_hits = member_hits = roslyn_hits = 0
    for field, target in SERVICE_FIELDS.items():
        creation = re.compile(rf"^\s*{field}\s*=\s*new\s+{target}\s*\(")
        matches = [i for i, line in enumerate(lines, start=1) if creation.match(line)]
        if len(matches) != 1:
            raise ValueError(f"{field} 的人工基准需要重新核对，匹配到 {len(matches)} 行。")
        start = matches[0]
        authored = any(
            edge["From"] == "PetServices" and edge["To"] == target
            and edge["Field"] == field and edge["Line"] == start
            for edge in mermaid["Edges"]
        )
        member = any(
            entry["owner"] == "PetServices" and entry["name"] == field
            and entry["target"] == target for entry in ilspy["members"]
        )
        type_name = f"ElymsPet.{target}"
        bound = [
            edge for edge in roslyn["edges"] if edge["kind"] == "creates"
            and edge["from"] == "ElymsPet.PetServices" and edge["to"] == type_name
            and edge["assignedMember"] == "ElymsPet.PetServices." + field
            and edge["isService"] and edge["line"] == start
        ]
        mermaid_hits += authored
        member_hits += member
        roslyn_hits += bool(bound)
        if authored:
            authored_branches.append(f'<li><code>{target}</code> · <a href="#L{start}">L{start}</a></li>')
        if member:
            member_rows.append(f'<li><code>+ {target} {field}</code></li>')
        author_note = f"创建 → {target} · {anchor(start)}" if authored else "缺少匹配的创建边"
        field_note = f"<code>{target} {field}</code> · 成员类型" if member else "模型中未找到该字段"
        semantic_note = f"调用 <code>{target}</code> 构造函数 · {anchor(start)}" if bound else "缺少匹配的绑定结果"
        # 一个服务可能接收另一个服务的实例，也可能接收它的方法组。
        supplied = [
            f'<code>{escape(edge["parameter"])} ← {escape(edge["expression"])}</code>'
            for edge in roslyn["edges"] if edge["kind"] == "supplies" and edge["from"] == type_name
        ]
        details = ""
        if supplied:
            details = "<dt>依赖实参</dt><dd>" + "，".join(supplied) + "</dd>"
        opened = " open" if field == "Conversation" else ""
        if bound:
            branches.append(f'<li><a href="#service-{field}"><code>{target}</code></a></li>')
        end = bound[0]["endLine"] if bound else start
        excerpt = escape("\n".join(lines[start - 1:end]))
        articles.append(f"""<details id="service-{field}"{opened}>
<summary>{target} · {field}</summary>
<dl class="facts"><dt>Mermaid</dt><dd>{author_note}</dd>
<dt>ILSpy</dt><dd>{field_note}</dd><dt>Roslyn</dt><dd>{semantic_note}</dd>{details}</dl>
<pre class="evidence">{excerpt}</pre></details>""")
    listing = "".join(
        f'<span id="L{i}"><a href="#L{i}">{i}</a>{escape(line)}</span>'
        for i, line in enumerate(lines, start=1)
    )
    layout = Template((HERE / "comparison.html").read_text(encoding="utf-8"))
    additional_types = [
        edge["to"].rsplit(".", 1)[-1] for edge in roslyn["edges"]
        if edge["kind"] == "creates" and not edge["isService"]
    ]
    html = layout.substitute(
        services="\n".join(articles), branches="\n".join(branches), source_lines=listing, digest=digest,
        authored_branches="\n".join(authored_branches), member_rows="\n".join(member_rows),
        mermaid_hits=mermaid_hits, member_hits=member_hits, roslyn_hits=roslyn_hits,
        ilspy_creates=int(ilspy["metrics"]["creationRelationCount"]),
        other_types=escape("、".join(additional_types)),
        deferred=int(roslyn["diagnostics"]["deferredCreationsExcluded"]),
    )
    for name in ("mermaid/index.html", "ilspy/index.html"):
        if not (OUTPUT / name).is_file():
            raise FileNotFoundError(OUTPUT / name)
    destination = OUTPUT / "index.html"
    with tempfile.TemporaryDirectory(dir=OUTPUT) as temporary_dir:
        temporary_path = Path(temporary_dir) / "index.html"
        temporary_path.write_text(html, encoding="utf-8")
        temporary_path.replace(destination)
    print(f"Mermaid {mermaid_hits}/6, ILSpy fields {member_hits}/6, Roslyn {roslyn_hits}/6")
    print(destination)


if __name__ == "__main__":
    render()
