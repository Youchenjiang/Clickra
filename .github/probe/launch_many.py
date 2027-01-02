"""Temporary: opens the macOS app again and again and counts how often it stops by itself before its window is ready."""
import json, os, signal, subprocess, sys, tempfile, threading, time
from pathlib import Path

binary, seconds, workers, out = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), Path(sys.argv[4])
end = time.time() + seconds
lock = threading.Lock()
total = {"launches": 0, "ready": 0, "timeouts": 0, "crashes": []}


def work(n):
    while time.time() < end:
        with tempfile.TemporaryDirectory() as d:
            Path(d, "settings.conf").write_text("language=zh-TW\nCheckForUpdates=false\n")
            err = Path(d, "err.txt")
            with err.open("wb") as f:
                p = subprocess.Popen([binary], stdout=f, stderr=f, env={**os.environ, "CLICKRA_DATA_DIR": d})
            limit, state = time.time() + 20, "timeouts"
            while time.time() < limit:
                if p.poll() is not None:
                    state = "crash"
                    break
                if any("Registered NSServices" in x.read_text(errors="replace") for x in Path(d, "logs").glob("*.log")):
                    state = "ready"
                    break
                time.sleep(0.03)
            if state != "crash":
                p.kill()
                p.wait()
            with lock:
                total["launches"] += 1
                if state == "crash":
                    total["crashes"].append({"code": p.returncode, "text": err.read_text(errors="replace")[:1500]})
                else:
                    total[state] += 1


threads = [threading.Thread(target=work, args=(n,)) for n in range(workers)]
[t.start() for t in threads]
[t.join() for t in threads]
out.parent.mkdir(parents=True, exist_ok=True)
out.write_text(json.dumps(total, indent=1, ensure_ascii=False))
print({k: (len(v) if isinstance(v, list) else v) for k, v in total.items()})
for c in total["crashes"][:3]:
    print(c["code"], c["text"])
