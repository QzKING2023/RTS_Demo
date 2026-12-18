"""Verify the frozen Atlas M1a through M1d sets without replacing any manifest."""
import hashlib
import sys
sys.dont_write_bytecode = True
from catalog import DOC, ART, IDS, MODEL, ROOT, folder, source
from layouts import FILES

SUBMISSION = "15caa4e962dc415a9eecd0cb674ba5ad0bfc22008871239c292635670465f32a"

def digest(path):
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()

def review_files():
    paths = [ART / file for file in FILES.values()]
    for code in IDS:
        paths.append(source(code))
        paths.extend(folder(code) / (MODEL[code] + suffix) for suffix in (".fbx", "AO.png", "Rig.json"))
    return sorted(path.relative_to(ROOT).as_posix() for path in paths)

def verify(manifest, expected):
    lines = manifest.read_text(encoding="utf-8-sig").splitlines()
    if len(lines) != expected:
        raise ValueError(f"Unexpected line count in {manifest}")
    names = set()
    for line in lines:
        checksum, name = line.split("  ", 1)
        if name in names or digest(ROOT / name) != checksum:
            raise ValueError("Duplicate or modified asset: " + name)
        names.add(name)
    print("PASS", manifest.parent.name, manifest.name, len(names))
    return names

def accepted():
    files = set()
    for batch, total in (("m1a", 19), ("m1b", 42), ("m1c", 62)):
        manifest = DOC.parent / batch / "approved.sha256"
        files.add(manifest)
        files.update(ROOT / name for name in verify(manifest, total))
    review, approved = DOC / "review.sha256", DOC / "approved.sha256"
    # Git can convert both text lists to CRLF on Windows. Assets always use raw file bytes.
    canonical = review.read_bytes().replace(b"\r\n", b"\n")
    if hashlib.sha256(canonical).hexdigest() != SUBMISSION or review.read_bytes() != approved.read_bytes():
        raise ValueError("M1d approval must match the reviewed manifest")
    models = verify(approved, 34)
    if models != set(review_files()):
        raise ValueError("M1d model list differs from the approved set")
    files.update((review, approved))
    files.update(ROOT / name for name in models)
    return files

if __name__ == "__main__":
    if len(sys.argv) != 1:
        raise SystemExit("Read-only verification. Run checksums.py without arguments.")
    accepted()
