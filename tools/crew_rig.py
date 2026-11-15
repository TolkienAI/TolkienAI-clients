#!/usr/bin/env python3
"""A scratch TolkienAI service for the clients' acceptance tests. Standard library only.

It runs the REAL backend code (routes, crew loop, tool gate, approval queue,
token counter) from the live repo, read-only, in a throwaway home on a loopback
port. Only the brain is a stand-in, so no tokens are spent and the owner's
real service, bots and data are never touched.

    python3 tools/crew_rig.py --port 28787 --control 28788 [--seed]

The stand-in brain answers from the words it is sent:
    "... run: <command>"   asks for the run_command tool with that command (an
                           approval, unless the command is allowlisted)
    "... [slow]"           waits three seconds first (to watch a task working)
    "... [prompt]"         answers with the system prompt it was given (to check what reaches a brain)
    anything else          "<bot> here. You said: <text>"

The control port (loopback only, test use only) answers:
    GET /code[?name=X]     a fresh one-time pairing code for this scratch service
    GET /state             bots, tasks and approvals as the stores hold them
    GET /stop              shut the rig down

Nothing is written into the live repo: bytecode caching is off and the home is
a temporary folder that is deleted on exit.
"""

import argparse
import json
import os
import re
import sys
import tempfile
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

sys.dont_write_bytecode = True                      # never drop __pycache__ into the live repo
REPO = os.environ.get("TOLKIENAI_REPO", "/home/errin/tolkienai")
_HOME = tempfile.TemporaryDirectory(prefix="tolkienai-crew-rig-")
os.environ["TOLKIENAI_HOME"] = _HOME.name           # a throwaway home; the owner's is never opened
os.environ.pop("TOLKIENAI_WORKSPACE", None)
sys.path.insert(0, REPO)

from tests.test_crew import CrewRig                 # noqa: E402  (the backend's own test rig)
from tests.test_slice3 import FakeBrain             # noqa: E402
from tolkienai import __version__, service          # noqa: E402
from tolkienai.brains import Completed, Delta, ToolCall, Usage  # noqa: E402

_RUN = re.compile(r"\brun:\s*(.+?)\s*$", re.S)
_WHO = re.compile(r"You are ([^,.\n]+)")


class WordsBrain(FakeBrain):
    """Answers from the words it is sent, so tests need no call ordering."""

    def send(self, messages, system, tools=None):
        self.calls += 1
        last = messages[-1]
        who = (_WHO.search(system or "") or [None, "TolkienAI"])[1].strip()
        usage = Usage(100, 10, 110, True)
        if last.role == "tool":
            parts = [f"{r.name}: {r.status}" + (f" — {str(r.content.get('stdout') or '').strip()}"
                                                if isinstance(r.content, dict) and r.content.get("stdout") else "")
                     for r in last.tool_results]
            text = "Finished. " + "; ".join(parts)
            yield Delta(text)
            yield Completed(text, usage, "fake-1")
            return
        said = next((m.text for m in reversed(messages) if m.role == "user"), "")
        if "[prompt]" in said:
            text = "SYSTEM PROMPT:\n" + (system or "(none)")
            yield Delta(text)
            yield Completed(text, usage, "fake-1")
            return
        if "[slow]" in said:
            time.sleep(3)
        wanted = _RUN.search(said)
        if wanted:
            call = ToolCall(f"k{self.calls}", "run_command", {"command": wanted.group(1), "reason": "you asked me to run it"})
            yield Completed("", usage, "fake-1", tool_calls=[call])
            return
        text = f"{who} here. You said: {said}"
        yield Delta(text)
        yield Completed(text, usage, "fake-1")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--port", type=int, default=28787)
    parser.add_argument("--control", type=int, default=28788)
    parser.add_argument("--seed", action="store_true", help="start with two example bots and one finished task")
    args = parser.parse_args()

    rig = CrewRig(brains={"gemini": WordsBrain()})
    rig.cfg["service"]["port"] = args.port
    rig.cfg["crew"]["poll_s"] = 0.2
    rig.crew.cfg = rig.cfg["crew"]
    httpd = service.make_server(rig.agent)
    httpd.RequestHandlerClass.app = rig.app
    # make_server builds a web app (and crew) of its own, which hooks the agent's per-turn calls to ITS
    # files; the rig serves rig.app, so point them back at the rig's crew (bot-settings services and on:
    # the soul/memory/skills context each turn gets, and the daily log each answered turn writes).
    for hook in ("standing", "after_turn"):
        if hasattr(rig.crew, hook):
            setattr(rig.agent, hook, getattr(rig.crew, hook))
    stop = threading.Event()

    if args.seed:
        # Example bots for screenshots and UI checks. Invented here; not anyone's real crew.
        rig.bot("Wren", "drafts blog posts", group="writing", personality="Dry wit. Short sentences.")
        rig.bot("Ada", "android builds and releases", group="apps", tools="commands")
        rig.bot("Quill", "proofreads and tightens copy", group="writing")
        rig.crew.assign("draft a post about owls", bot="wren", by="rig-seed", door="test")

    class Control(BaseHTTPRequestHandler):
        def log_message(self, *a):
            pass

        def do_GET(self):
            url = urlparse(self.path)
            if url.path == "/code":
                name = (parse_qs(url.query).get("name") or ["test device"])[0]
                body = rig.nodes.new_code(name)
            elif url.path == "/state":
                body = {"bots": rig.crew.bots.list(), "tasks": rig.crew.tasks.list(),
                        "approvals": rig.queue.list(include_closed=True),
                        "workspace": sorted(p.name for p in rig.ws.iterdir())}
            elif url.path == "/stop":
                body = {"ok": True}
                stop.set()
            else:
                self.send_error(404)
                return
            data = json.dumps(body).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(data)))
            self.end_headers()
            self.wfile.write(data)

    control = ThreadingHTTPServer(("127.0.0.1", args.control), Control)
    control.daemon_threads = True
    threading.Thread(target=httpd.serve_forever, kwargs={"poll_interval": 0.05}, daemon=True).start()
    threading.Thread(target=control.serve_forever, kwargs={"poll_interval": 0.05}, daemon=True).start()
    threading.Thread(target=rig.crew.serve, args=(stop,), daemon=True).start()
    print(json.dumps({"rig": "ready", "version": __version__, "url": f"http://127.0.0.1:{httpd.server_address[1]}",
                      "control": f"http://127.0.0.1:{args.control}", "home": _HOME.name, "pid": os.getpid()}),
          flush=True)
    try:
        while not stop.wait(0.5):
            pass
    except KeyboardInterrupt:
        pass
    stop.set()
    rig.crew._wake.set()
    httpd.shutdown()
    control.shutdown()
    return 0


if __name__ == "__main__":
    sys.exit(main())
