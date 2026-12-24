"""从单次实机录像封装完整对局。短片只选原时间线中的连续片段，不补帧、改速或改动结算。"""
import csv
import json
from pathlib import Path
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from spec_budget import require

FPS = 30
FF = ["ffmpeg", "-nostdin", "-n", "-hide_banner", "-loglevel", "error"]
NAMES = {"overview": "全图态势", "base": "核心基地", "industry": "基地建设",
         "advance": "前线部队", "volley": "前线交火", "assault": "核心基地受击", "titan": "实验级巨像"}


def run(args):
    require("duel")
    subprocess.run(FF + args, cwd=folder, check=True)


def verify(movie, frames):
    probe = subprocess.check_output(["ffprobe", "-v", "error", "-select_streams", "v:0",
                                     "-count_packets", "-show_entries",
                                     "stream=width,height,codec_name,nb_read_packets,duration,pix_fmt",
                                     "-of", "json", movie], cwd=folder)
    stream = json.loads(probe)["streams"][0]
    print(movie, stream, flush=True)
    if ((stream["width"], stream["height"], stream["codec_name"], stream["pix_fmt"]) !=
            (1920, 1080, "h264", "yuv420p") or abs(int(stream["nb_read_packets"]) - frames) > 1 or
            abs(float(stream["duration"]) * FPS - frames) > 2):
        raise ValueError("视频规格或长度与实际录制帧不符。")


def sample(movie, frames, name):
    # 每个小图直接从成片解码，核对首尾、缩放和交火镜头。
    args, inputs = [], []
    for i, f in enumerate([15, 315] + [round(frames * i / 10) for i in range(1, 9)] + [frames-240, frames-40]):
        args += ["-ss", str(max(0, f / FPS)), "-threads", "1", "-i", movie]
        inputs.append(f"[{i}:v]trim=end_frame=1,scale=416:234,setpts=PTS-STARTPTS[v{i}]")
    layout = [f"{416*(i%3)}_{234*(i//3)}" for i in range(12)]
    inputs.append("".join(f"[v{i}]" for i in range(12)) + "xstack=inputs=12:layout=" + "|".join(layout))
    run(args + ["-filter_complex", ";".join(inputs), "-frames:v", "1", "-update", "1", name])


def best_moment(rows, start, end, length):
    # 只从实际有火力或机动的区域中找高峰，优先保留完整运镜。
    def score(f):
        part = rows[f:f+length:6]
        return (sum(min(6, int(r["fire"])) + 3 * int(r["coreDamage"]) +
                    (r["shot"] in ("volley", "assault", "titan")) * 4 -
                    3 * (r["shot"] == "overview") for r in part) +
                min(40, int(part[-1]["totalShots"]) - int(part[0]["totalShots"])) -
                sum(4 for x, y in zip(part, part[1:]) if x["shot"] != y["shot"]))
    return max(range(start, end - length + 1, 6), key=score)


def select(rows, finish):
    n = len(rows)
    stop = n - finish["tableFrames"]
    first = next((i for i, row in enumerate(rows) if int(row["totalShots"]) > 0), stop // 3)
    if stop < 80 * FPS:
        return [(0, n, "天狼星峡湾   ·   1v1")]
    clips = [(0, 13 * FPS, "天狼星峡湾    /    1v1")]
    start = max(14 * FPS, min(first - 2 * FPS, stop - 62 * FPS))
    if start > 26 * FPS:
        clips.append((16 * FPS, 8 * FPS, "开局部署"))
    clips.append((start, 10 * FPS, "首次交火" if start <= first < start + 10 * FPS else "战线展开"))
    start += 10 * FPS
    end = stop - 16 * FPS
    count = min(4, (end - start) // (10 * FPS))
    for i in range(count):
        low = start + (end-start)*i // count
        high = start + (end-start)*(i+1) // count
        mark = best_moment(rows, low, high, 10 * FPS)
        middle = rows[mark+5*FPS]
        label = NAMES[middle["shot"]]
        if any(r["shot"] == "assault" for r in rows[mark:mark+7*FPS]):
            label = "核心基地受击"
        clips.append((mark, 10 * FPS, label))
    clips.append((end, n - end, "决胜时刻"))
    return clips


def ass_time(f):
    t = round(f * 100 / FPS)
    return f"{t // 360000}:{t // 6000 % 60:02d}:{t // 100 % 60:02d}.{t % 100:02d}"


def captions(clips, rows):
    parts = ["""[Script Info]
ScriptType: v4.00+
PlayResX: 1920
PlayResY: 1080
ScaledBorderAndShadow: yes
[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: Label,Microsoft YaHei,39,&H00FFFFFF,&H00FFFFFF,&H001B150F,&H001B150F,-1,0,0,0,100,100,1,0,1,0,0,7,0,0,0,1
[Events]
Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
"""]
    total = 0
    for i, (frame, duration, title) in enumerate(clips):
        tick = int(rows[frame]["tick"])
        time = tick // FPS
        small = f"ATLAS    /    {i+1:02d}         局内  {time//60:02d}:{time%60:02d}"
        if not i:
            small = "RTS   DEMO       /       基准 AI 对战"
        prefix = f"Dialogue: 0,{ass_time(total+6)},{ass_time(total+min(duration-6, 4*FPS))},Label,,0,0,0,,"
        def line(attributes, text):
            parts.append(prefix + r"{\an7\fad(200,320)" + attributes + "}" + text + "\n")
        line(r"\pos(52,876)\p1\1c&H1F170E&\1a&H22&", "m 0 0 l 460 0 460 124 0 124")
        line(r"\pos(52,876)\p1\1c&HEEE03D&", "m 0 0 l 6 0 6 124 0 124")
        line(r"\pos(84,896)\fs23\1c&HEEE03D&", small)
        line(r"\pos(82,932)", title)
        total += duration
    (folder / "titles.ass").write_text("".join(parts), encoding="utf-8-sig")


def highlights(clips, rows):
    captions(clips, rows)
    filters, args = [], []
    for i, (f, length, title) in enumerate(clips):
        args += ["-ss", f"{f/FPS:.6f}", "-threads", "2", "-i", "take.mkv"]
        filters.append(f"[{i}:v]trim=end_frame={length},settb=1/{FPS},setpts=N[v{i}]")
    inputs = "".join(f"[v{i}]" for i in range(len(clips)))
    filters.append(f"{inputs}concat=n={len(clips)}:v=1:a=0,ass=titles.ass,format=yuv420p")
    frames = sum(clip[1] for clip in clips)
    short = "Atlas-1v1-Highlights.mp4"
    run(args + ["-filter_complex", ";".join(filters), "-an", "-c:v", "libx264", "-threads", "8",
                "-preset", "veryfast", "-crf", "18", "-r", "30", "-movflags", "+faststart", short])
    verify(short, frames)
    sample(short, frames, "highlights-preview.jpg")


def main():
    require("duel")
    finish = json.loads((folder / "finish.json").read_text(encoding="utf-8-sig"))
    with (folder / "camera.csv").open(encoding="utf-8-sig", newline="") as track:
        rows = list(csv.DictReader(track))
    n = len(rows)
    if (n != finish["frames"] or int(rows[0]["tick"]) > 8 or int(rows[-1]["tick"]) != finish["tick"] or
            any(int(r["frame"]) != i or i and not 0 <= int(r["tick"]) - int(rows[i-1]["tick"]) <= 6
                for i, r in enumerate(rows))):
        raise ValueError("实机刻数或帧序列不连续。")
    team = finish["seats"] == 2
    movie = "Atlas-2v2-Isis.mp4" if team else "Atlas-1v1-Fjord.mp4"
    title = "伊西斯火山口湾 2v2" if team else "天狼星峡湾 1v1"
    marks = [(0, "全图与双方基地")]
    for i, row in enumerate(rows):
        if row["shot"] in ("volley", "assault", "titan") and i > marks[-1][0] + FPS * 45 and i < n - FPS * 25:
            marks.append((i, NAMES[row["shot"]]))
    marks += [(n - 20 * FPS, "决胜时刻"), (n - finish["tableFrames"], "赛后战报")]
    marks = sorted((f, name) for f, name in marks if f >= 0)
    lines = [";FFMETADATA1", "title=阿特拉斯重工 · " + title]
    for (f, caption), (end, _) in zip(marks, marks[1:] + [(n, "")]):
        lines.extend(["[CHAPTER]", "TIMEBASE=1/30", f"START={f}", f"END={end}", "title=" + caption])
    (folder / "chapters.ffmeta").write_text("\n".join(lines) + "\n", encoding="utf-8")
    run(["-i", "take.mkv", "-f", "ffmetadata", "-i", "chapters.ffmeta", "-map", "0:v:0", "-c:v", "copy",
         "-map_metadata", "1", "-map_chapters", "1", "-movflags", "+faststart", movie])
    verify(movie, n)
    sample(movie, n, "preview.jpg")
    if not team:
        clips = select(rows, finish)
        (folder / "edit.json").write_text(json.dumps(clips, ensure_ascii=False, indent=2), encoding="utf-8")
        highlights(clips, rows)


if __name__ == "__main__":
    folder = Path(sys.argv[1]).resolve()
    main()
