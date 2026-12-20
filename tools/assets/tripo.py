"""Generates concept images and 3D models with the Tripo API. Standard library only.

    python tools/assets/tripo.py balance
    python tools/assets/tripo.py concept veh_mbt_heavy [--count 2]
    python tools/assets/tripo.py model veh_mbt_heavy --concept 1
    python tools/assets/tripo.py model veh_mbt_heavy --image path/to/picture.png

The API key is read from TRIPO_API_KEY. Results go to art/raw/<id>/, which is not committed.
Tripo only keeps results for 7 days, so everything is downloaded as soon as it is made.
"""
import argparse
import json
import os
import sys
import time
import urllib.error
import urllib.request
import uuid
from pathlib import Path

BASE = "https://openapi.tripo3d.ai/v3"
ROOT = Path(__file__).resolve().parents[2]
MANIFEST = json.loads((Path(__file__).parent / "manifest.json").read_text(encoding="utf-8"))


def api_key():
    key = os.environ.get("TRIPO_API_KEY")
    if not key and os.name == "nt":
        # A variable set after this program's parent started is only in the registry yet.
        import winreg
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as k:
                key = winreg.QueryValueEx(k, "TRIPO_API_KEY")[0]
        except OSError:
            pass
    if not key:
        sys.exit("TRIPO_API_KEY is not set. See tools/assets/README.md.")
    return key.strip()


def call(path, body=None, data=None, content_type="application/json"):
    headers = {"Authorization": "Bearer " + api_key()}
    if body is not None:
        data = json.dumps(body).encode()
    if data is not None:
        headers["Content-Type"] = content_type
    request = urllib.request.Request(BASE + path, data=data, headers=headers)
    for attempt in range(20):
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                reply = json.load(response)
            break
        except urllib.error.HTTPError as e:
            # Too many tasks at once. The request was turned down, so nothing is charged for it.
            if e.code == 429 and attempt < 19:
                pause = e.headers.get("Retry-After", "")
                pause = min(int(pause), 120) if pause.isdigit() else 15
                print(f"  Tripo is busy, trying again in {pause} s", flush=True)
                time.sleep(pause)
                continue
            sys.exit(f"Tripo answered {e.code} for {path}: {e.read().decode(errors='replace')[:600]}")
        except urllib.error.URLError as e:
            sys.exit(f"Could not reach Tripo: {e.reason}")
    if reply.get("code") != 0:
        sys.exit(f"Tripo refused {path}: {reply}")
    return reply["data"]


def upload(image):
    boundary = uuid.uuid4().hex
    kind = "jpeg" if image.suffix.lower() in (".jpg", ".jpeg") else image.suffix.lower().lstrip(".")
    head = (f"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"input{image.suffix}\"\r\n"
            f"Content-Type: image/{kind}\r\n\r\n").encode()
    data = head + image.read_bytes() + f"\r\n--{boundary}--\r\n".encode()
    return call("/files", data=data, content_type="multipart/form-data; boundary=" + boundary)["file_token"]


def wait(task_id):
    deadline = time.time() + 900
    last = None
    while time.time() < deadline:
        task = call("/tasks/" + task_id)
        status = task.get("status")
        line = f"  {status} {task.get('progress', 0)}%"
        if line != last:
            print(line, flush=True)
            last = line
        if status == "success":
            return task
        if status in ("failed", "cancelled", "banned", "expired"):
            sys.exit(f"Task {task_id} {status}: {task.get('error_message')} (failed tasks are not charged)")
        time.sleep(3)
    sys.exit(f"Task {task_id} is still not finished after 15 minutes")


def download(url, target):
    if not url.startswith("https://"):
        sys.exit("Refusing to download from a non-https address")
    # No Authorization header: the file is served from another host.
    with urllib.request.urlopen(url, timeout=300) as response:
        data = response.read(200 * 1024 * 1024)
    target.write_bytes(data)
    print(f"  saved {target.relative_to(ROOT)} ({len(data) / 1024:.0f} KB)")


def asset(asset_id):
    for a in MANIFEST["assets"]:
        if a["id"] == asset_id:
            return a
    sys.exit("Unknown asset. Known: " + ", ".join(a["id"] for a in MANIFEST["assets"]))


def folder(asset_id):
    path = ROOT / "art" / "raw" / asset_id
    path.mkdir(parents=True, exist_ok=True)
    return path


def history(path):
    file = path / "tasks.json"
    return json.loads(file.read_text(encoding="utf-8")) if file.exists() else []


def record(path, entry):
    (path / "tasks.json").write_text(json.dumps(history(path) + [entry], indent=2), encoding="utf-8")


def cost(task):
    amount = task.get("cost_amount")
    return f"{amount} {task.get('currency', '')}".strip() if amount is not None else "unknown"


def concept(args):
    a, path = asset(args.id), folder(args.id)
    template = MANIFEST["buildingTemplate" if a["kind"] == "building" else "vehicleTemplate"]
    prompt = template.format(description=a["description"])
    for _ in range(args.count):
        number = 1 + sum(1 for h in history(path) if h["type"] == "concept")
        print(f"{args.id}: concept {number}")
        task = wait(call("/generation/text-to-image", {"prompt": prompt, "model": MANIFEST["imageModel"], "size": "2048x2048"})["task_id"])
        record(path, {"type": "concept", "number": number, "task_id": task["task_id"], "cost": cost(task), "prompt": prompt})
        download(task["output"]["generated_image_url"], path / f"concept_{number}.png")
        print(f"  cost: {cost(task)}")


def model(args):
    a, path = asset(args.id), folder(args.id)
    if args.image:
        source, used = upload(Path(args.image)), str(args.image)
    else:
        picture = path / f"concept_{args.concept}.png"
        if not picture.exists():
            sys.exit(f"No {picture.name} for {args.id}; run the concept command first")
        source, used = upload(picture), picture.name
    print(f"{args.id}: model from {used}")
    task = wait(call("/generation/image-to-model", {
        "input": source, "model": MANIFEST["meshModel"], "face_limit": min(a["triangles"], 20000), "texture": True, "pbr": True,
    })["task_id"])
    record(path, {"type": "model", "task_id": task["task_id"], "cost": cost(task), "source": used})
    download(task["output"]["model_url"], path / "model.glb")
    if task["output"].get("rendered_image_url"):
        download(task["output"]["rendered_image_url"], path / "render.png")
    print(f"  cost: {cost(task)}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    commands.add_parser("balance")
    c = commands.add_parser("concept")
    c.add_argument("id")
    c.add_argument("--count", type=int, default=1, choices=range(1, 5))
    m = commands.add_parser("model")
    m.add_argument("id")
    source = m.add_mutually_exclusive_group(required=True)
    source.add_argument("--concept", type=int)
    source.add_argument("--image")
    args = parser.parse_args()
    if args.command == "balance":
        data = call("/account/balance")
        print(json.dumps(data, indent=2))
    else:
        {"concept": concept, "model": model}[args.command](args)


if __name__ == "__main__":
    main()
