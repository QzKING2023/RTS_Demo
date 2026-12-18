"""Assemble the portable T1 contact sheets and review page from local evidence."""
import argparse
import shutil
import subprocess
from pathlib import Path
from zipfile import ZipFile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
BUILD = ROOT / "Builds/AtlasT1"
GALLERY = BUILD / "Gallery"
LOGS = ROOT / "Logs/AtlasT1"
DOCS = ROOT / "docs/replays/atlas/batch0"
NAMES = {113: "Surveyor", 123: "Lobber", 124: "Skipper", 106: "Engineer", 111: "Linebacker"}
VIEWS = ("hero", "front", "side", "plan", "rear", "turn")
PLATES = ("squad", "row", "plan", "profile")
NATIVE = ("squad", "seats", "neutral", "line", "near55", "tactical65",
          "route55", "route65", "route-close", "route-map", "ai-map")
PARTS = ("lod0", "lod1", "lod2", "turn")
MATCH = ("hud", "near", "tactical", "close")


def ffmpeg(*args):
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *args], check=True)


def thumbnail(source, dest, width):
    dest.parent.mkdir(parents=True, exist_ok=True)
    ffmpeg("-i", source, "-vf", f"scale={width}:-2:flags=lanczos", "-frames:v", "1", "-q:v", "2", dest)


def encode_clip(source, video):
    # Unity Texture2D rows run from the bottom upwards.
    if source.stat().st_size != 1920 * 1080 * 3 * 240:
        raise ValueError(f"Expected 240 RGB24 frames in {source}")
    ffmpeg("-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", "1920x1080",
           "-framerate", "30", "-i", source, "-vf", "vflip,scale=out_color_matrix=bt709:out_range=tv",
           "-colorspace", "bt709", "-color_trc", "bt709", "-color_primaries", "bt709",
           "-c:v", "libx264", "-threads", "6", "-preset", "fast", "-crf", "16",
           "-pix_fmt", "yuv420p", "-movflags", "+faststart", video)


def encode(folder):
    sequence = []
    for unit in NAMES:
        encode_clip(folder / f"{unit}.rgb", GALLERY / f"{unit}.mp4")
        if unit != 111:
            sequence.append(f"file '../../Builds/AtlasT1/Gallery/{unit}.mp4'\n")
    # Concat inputs are relative to this file, including when the workspace moves.
    playlist = LOGS / "sequence.txt"
    playlist.write_text("".join(sequence), encoding="utf-8")
    ffmpeg("-f", "concat", "-safe", "0", "-i", playlist, "-c", "copy",
           "-movflags", "+faststart", BUILD / "Atlas-T1.mp4")


def mosaic(sources, output, captions=""):
    # Frame count, phase and lighting match. Camera clearance is shared by both versions of a model.
    inputs = []
    for source in sources:
        inputs.extend(["-i", source])
    ffmpeg(*inputs, "-filter_complex",
           "[0:v][1:v][2:v][3:v]xstack=inputs=4:layout=0_0|w0_0|0_h0|w0_h0:shortest=1" + captions,
           "-c:v", "libx264", "-threads", "8", "-preset", "fast", "-crf", "16",
           "-pix_fmt", "yuv420p", "-movflags", "+faststart", output)


def compare_orbits(previous):
    # Use the reshot originals. Cropping the old gallery would put the two versions at different scales.
    sources = []
    captions = [",drawbox=x=1918:y=0:w=4:h=ih:c=0x0d202e:t=fill",
                ",drawbox=x=0:y=1078:w=iw:h=4:c=0x0d202e:t=fill"]
    for row, unit in enumerate((123, 124)):
        original = previous / f"{unit}.mp4"
        frames = previous / f"{unit}.rgb"
        if frames.exists():
            encode_clip(frames, original)
        sources.extend((original, GALLERY / f"{unit}.mp4"))
        if Path("C:/Windows/Fonts/msyhbd.ttc").is_file():
            for col, (label, color) in enumerate((("调整前", "0xe9eff4"), ("调整后", "0x9df2fd"))):
                x, y = 36 + 1920 * col, 34 + 1080 * row
                captions.extend((
                    f",drawbox=x={x}:y={y}:w=360:h=82:c=0x071823@0.9:t=fill",
                    f",drawbox=x={x}:y={y}:w=7:h=82:c={color}:t=fill",
                    fr",drawtext=fontfile='C\:/Windows/Fonts/msyhbd.ttc':fontsize=43:"
                    f"text='{unit}   /   {label}':fontcolor={color}:x={x+30}:y={y+19}"))
    mosaic(sources, GALLERY / "proportions.mp4", "".join(captions))


def assemble(native, reference, docs, archive):
    items = [(HERE / "gallery.html", "index.html")]
    for unit, name in NAMES.items():
        folder = reference if unit == 111 else LOGS / name
        for view in VIEWS:
            items.append((folder / f"{view}.png", f"plates/{unit}-{view}.png"))
    items.extend((LOGS / "Parade" / f"{view}.png", f"plates/{view}.png") for view in PLATES)
    items.extend((native / f"{view}.png", f"urp/{view}.png") for view in NATIVE)
    for unit in NAMES:
        for pose in PARTS:
            view = f"{unit}-{pose}.png"
            items.append((native / view, "urp/" + view))
    for unit in (106, 113):
        for angle in MATCH:
            view = f"ai-{unit}-{angle}.png"
            items.append((native / view, "urp/" + view))
    items.append((BUILD / "Checks/editor.png", "urp/editor.png"))
    items.append((LOGS / "proportions.png", "plates/proportions.png"))
    paths = [GALLERY / "four.mp4", GALLERY / "proportions.mp4"]
    for src, rel in items:
        dest = GALLERY / rel
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(src, dest)
        paths.append(dest)
    for unit in NAMES:
        thumb = GALLERY / "thumb" / f"{unit}.jpg"
        thumbnail(GALLERY / "plates" / f"{unit}-hero.png", thumb, 240)
        paths.extend([thumb, GALLERY / f"{unit}.mp4"])
    for path in paths:
        if path.stat().st_size == 0:
            raise ValueError(path)
    if docs:
        for shot, width in (("plates/proportions", 1650), ("plates/squad", 2040), ("plates/row", 2310), ("plates/plan", 2310),
                            ("plates/profile", 2310), ("urp/squad", 1920), ("urp/seats", 1920),
                            ("urp/route55", 1920), ("urp/route65", 1920), ("urp/route-close", 1920),
                            ("urp/ai-106-hud", 1920), ("urp/ai-113-hud", 1920)):
            thumbnail(GALLERY / (shot + ".png"), DOCS / (shot.replace("/", "-") + ".jpg"), width)
        ffmpeg("-ss", "6.6", "-i", GALLERY / "proportions.mp4", "-frames:v", "1",
               "-vf", "scale=1920:-2:flags=lanczos", "-q:v", "2", DOCS / "urp-proportions.jpg")
        for unit in NAMES:
            if unit != 111:
                thumbnail(GALLERY / f"plates/{unit}-hero.png", DOCS / f"{unit}.jpg", 1280)
    print(len(paths), "local files,", sum(p.stat().st_size for p in paths), "bytes")
    if archive:
        package = BUILD / "Atlas-T1-Gallery.zip"
        with ZipFile(package, "w") as out:
            for path in paths:
                out.write(path, path.relative_to(GALLERY).as_posix())
        with ZipFile(package) as check:
            assert check.testzip() is None
            print("Archive checked:", len(check.namelist()), package)

        # Keep relative library paths intact so the assembly opens outside the repository.
        portable = BUILD / "Atlas-T1-Blender.zip"
        with ZipFile(portable, "w") as out:
            out.write(HERE.parent / "AtlasT1.blend", "AtlasT1.blend")
            for name in NAMES.values():
                path = HERE.parent / name / f"{name}.blend"
                out.write(path, path.relative_to(HERE.parent).as_posix())
        with ZipFile(portable) as check:
            assert check.testzip() is None
            print("Sources checked:", len(check.namelist()), portable)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--native", type=Path, default=LOGS / "Native9")
    parser.add_argument("--motion", type=Path, default=LOGS / "Motion9")
    parser.add_argument("--previous", type=Path, default=LOGS / "Proportion/PreviousMotion")
    parser.add_argument("--reference", type=Path, default=ROOT / "Builds/Atlas111/Gallery")
    parser.add_argument("--encode", action="store_true", help="Encode the raw 1080p turntables.")
    parser.add_argument("--mosaic", action="store_true", help="Rebuild both 4K comparisons from the individual clips.")
    parser.add_argument("--docs", action="store_true", help="Refresh the small repository previews.")
    parser.add_argument("--zip", action="store_true", help="Package the offline review with original PNG and MP4.")
    args = parser.parse_args()
    GALLERY.mkdir(parents=True, exist_ok=True)
    if args.encode:
        encode(args.motion)
    if args.encode or args.mosaic:
        mosaic([GALLERY / f"{unit}.mp4" for unit in (113, 123, 124, 106)], GALLERY / "four.mp4")
        compare_orbits(args.previous)
    assemble(args.native, args.reference, args.docs, args.zip)
