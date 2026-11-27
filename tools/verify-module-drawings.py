"""在独立浏览器配置下检查批量图馆中的每个结果。"""

import argparse
import re
import subprocess
import tempfile
from html.parser import HTMLParser
from pathlib import Path


class Gallery(HTMLParser):
    def __init__(self):
        super().__init__()
        self.entries = 0
        self.paths = []

    def handle_starttag(self, tag, attrs):
        if tag == "li":
            self.entries += 1
        if tag == "a":
            name = dict(attrs).get("href", "")
            if not re.fullmatch(r"[a-f0-9]{64}\.html", name):
                raise ValueError(f"意外的图页地址 {name!r}")
            self.paths.append(name)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("gallery", type=Path)
    parser.add_argument("--browser", type=Path, required=True)
    args = parser.parse_args()
    directory = args.gallery.resolve()
    gallery = Gallery()
    gallery.feed((directory / "index.html").read_text(encoding="utf-8-sig"))
    if not gallery.entries or len(set(gallery.paths)) != gallery.entries:
        raise ValueError("图馆存在失败或重复的项目。")
    diagrams = skipped = 0
    with tempfile.TemporaryDirectory(prefix="module-drawing-") as profile:
        for name in gallery.paths:
            path = directory / name
            if "<p>本模块无需绘图</p>" in path.read_text(encoding="utf-8-sig"):
                skipped += 1
                continue
            result = subprocess.run(
                [str(args.browser), "--headless", "--disable-gpu", "--no-first-run",
                 "--disable-background-networking", "--host-resolver-rules=MAP * ~NOTFOUND",
                 "--user-data-dir=" + profile, "--virtual-time-budget=8000", "--dump-dom",
                 path.as_uri()],
                capture_output=True, timeout=35, check=True,
            )
            if not re.search(rb'<div id="canvas"[^>]*data-rendered="yes"[^>]*>\s*<svg\b', result.stdout):
                raise ValueError(f"本地 Mermaid 未渲染 SVG：{path}")
            diagrams += 1
    print(f"{gallery.entries} modules, {diagrams} SVG rendered, {skipped} planned skips.")


if __name__ == "__main__":
    main()
