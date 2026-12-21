"""Build a local V36 review page from one run without modifying the PNGs."""
import csv
from html import escape
from pathlib import Path
import sys
from urllib.parse import quote


def gallery(run):
    retake = (run / "retake").is_dir()
    shots = run / ("retake" if retake else "shots")
    reference = run.parent.parent / "flora-round3"
    originals = sorted(reference.glob("*.png"))
    if len(originals) != 38:
        raise ValueError(f"Expected 38 Round 3 originals in {reference}, found {len(originals)}")

    def url(path):
        if not path.is_file():
            raise FileNotFoundError(path)
        return quote(path.relative_to(run.parent.parent).as_posix())

    def pair(left, right, title, labels):
        a, b = url(left), url(right)
        return f"""<article><h3>{escape(title)}</h3>
        <div class="pair"><img loading="lazy" src="{b}" alt="{labels[1]}">
        <img loading="lazy" src="{a}" alt="{labels[0]}">
        <input type="range" aria-label="左右比較" oninput="this.parentNode.style.setProperty('--cut',this.value+'%')"></div>
        <a href="{a}">← {labels[0]}</a>　<a href="{b}">{labels[1]} →</a></article>"""

    def grid(paths):
        return '<div class="grid">' + ''.join(
            f'<a href="{url(p)}"><img loading="lazy" src="{url(p)}" alt="">{escape(p.stem)}</a>'
            for p in paths) + '</div>'

    page = ["""<!doctype html><html lang="zh-Hant"><meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1"><base href="../../">
    <title>COSMIMERA · 植被選圖</title><style>
    body{margin:auto;padding:2vw;max-width:1200px;background:#101c1c;color:#eef3e5;font:16px/1.6 system-ui}
    a{color:#a1e4cc}h2{margin-top:3em;color:#ffda93}img{width:100%;display:block}
    .grid{display:grid;gap:20px;grid-template-columns:repeat(auto-fit,minmax(min(330px,100%),1fr))}
    .pair{position:relative;--cut:50%;aspect-ratio:16/9}
    .pair img+img{position:absolute;inset:0;clip-path:inset(0 calc(100% - var(--cut)) 0 0)}
    .pair:after{content:'';position:absolute;inset:0 auto 0 var(--cut);border-left:1px solid white;pointer-events:none}
    input{position:absolute;inset:0;width:100%;height:100%;margin:0;opacity:0;cursor:ew-resize}
    .pair:focus-within{outline:2px solid #ffda93}
    </style><h1>COSMIMERA　植被選圖</h1>
    <p>拖曳畫面或用方向鍵移動分界。點圖下連結開啟原檔。動態物件可能有相位差。</p>"""]
    tests = ("edit.xml", "play.xml", "isolated.xml", "retake.xml") if retake else (
        "edit/results.xml", "shots/results.xml", "isolated/results.xml")
    for name in ("acceptance-report.md", f"{shots.name}/v33-report.md", "isolated/v34-tiers.md",
                 "isolated/v34-forest-transit.csv", "soak/v35-report.md" if retake else "shots/v35-report.md",
                 "shots/lod-audit.md", "shots/lod-route.csv", f"{shots.name}/meadow-manifest.json",
                 f"{shots.name}/season-manifest.json", *tests):
        page.append(f'<a href="{url(run / name)}">{name}</a>　')
    if (shots / "v36-winter-willows.png").is_file():
        page.append("<h2>冬柳枝形與冠幅</h2>")
        previous = run / "before/season-winter-tree.png"
        if previous.is_file():
            page.append(pair(previous, shots / previous.name, "冬柳近景", ("前一版", "本輪")))
        page.append(pair(run.parent.parent / "V11-14/captures/v11-winter-skeletons.png",
                         shots / "v11-winter-skeletons.png", "冬季骨架", ("V11", "本輪")))
        page.append(grid([shots / "v36-winter-willows.png"]))
    page.append("<h2>01　戰鬥區與聚落</h2>")
    page.append(pair(shots / "v33-combat-zone.png", shots / "v33-combat-proc.png",
                     "樹冠剪影、敵人與礦脈辨識度", ("匯入模型", "程序化")))
    page.append(grid(sorted(shots.glob("v33-*.png"))))
    page.append("<h2>02　林地與花海畫質分級 · PC Editor</h2>")
    for scene in ("dense_forest", "flower_meadow"):
        page.append(grid(run / "isolated" / f"v34-{tier}-{scene}.png"
                         for tier in ("Desktop60", "SteamDeck800p", "LowSpec")))
    page.append("<h2>03　移動連續幀與遠近交接</h2>")
    with (run / "shots/lod-route.csv").open(encoding="utf-8-sig") as stream:
        route = list(csv.DictReader(stream))
    for mode in ("walk", "sprint", "glide"):
        gaps = [int(row["farOnly72To90"]) for row in route if row["mode"] == mode]
        page.append(f"<p>{mode} · 72–90 m 僅有遠模 {sum(n > 0 for n in gaps)} / {len(gaps)} 步，"
                    f"單步最多 {max(gaps)} 株。</p>")
    for mode in ("walk", "sprint", "glide", "lod", "root", "limit"):
        frames = sorted((run / "shots").glob(f"{mode}-*.png"))
        if not frames:
            raise ValueError(f"Missing {mode} frames")
        page.append(f"<details><summary>{mode} · {len(frames)}</summary>{grid(frames)}</details>")
    page.append(grid(sorted(shots.glob("*-route-*.png"))))
    if retake:
        page.append("<h2>04　相機位置對林下日照的影響</h2>")
        for name in ("season-summer-near.png", "season-autumn-floor.png", "season-winter-tree.png"):
            page.append(pair(run / "shots" / name, shots / name, name, ("重拍前", "重拍後")))
    else:
        page.append("<h2>04　滑翔逐幀耗時</h2>")
        for tier in ("Desktop60", "SteamDeck800p", "LowSpec"):
            trace = run / "isolated" / f"v34-{tier}-glide.csv"
            with trace.open(encoding="utf-8-sig") as stream:
                times = [float(row["ms"]) for row in csv.DictReader(stream)]
            over = sum(t > 1000 / 60 for t in times)
            page.append(f'<p><a href="{url(trace)}">{tier}</a>　超過 60 fps 預算 {over} / {len(times)} 幀</p>')
    page.append("<h2>05　第三輪與本輪 · 38 組</h2><p>依同名鏡位配對。第三輪缺少相機紀錄，樹木與根部依最近樹木取景。</p>")
    for original in originals:
        page.append(pair(original, shots / original.name, original.stem, ("第三輪", "本輪")))
    page.append("<h2>06　地被、逆光與林緣</h2>")
    for pattern in ("cover-*.png", "*-backlit.png", "*-edge.png"):
        page.append(grid(sorted(shots.glob(pattern))))
    (run / "index.html").write_text("\n".join(page) + "</html>", encoding="utf-8")


if __name__ == "__main__":
    gallery(Path(sys.argv[1]).resolve())
