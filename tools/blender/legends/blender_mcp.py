# Envoie un script au Blender ouvert (extension officielle Blender Lab MCP, port 9876) ; {{cle}} est remplace par cle=valeur.
import json, socket, sys

def run(code, timeout=600):
    s = socket.create_connection(("127.0.0.1", 9876), timeout=timeout)
    s.sendall(json.dumps({"type": "execute", "code": code, "strict_json": False}).encode() + b"\0")
    buf = b""
    while not buf.endswith(b"\0"):
        chunk = s.recv(1 << 20)
        if not chunk: break
        buf += chunk
    s.close()
    return json.loads(buf.rstrip(b"\0").decode("utf-8", "replace"))

if __name__ == "__main__":
    code = open(__import__("os").path.join(__import__("os").path.dirname(__import__("os").path.abspath(__file__)), "ctx.py"), encoding="utf-8").read() + chr(10) + open(sys.argv[1], encoding="utf-8").read()
    for a in sys.argv[2:]:
        k, v = a.split("=", 1)
        code = code.replace("{{" + k + "}}", v)
    r = run(code)
    if r.get("stdout"): print(r["stdout"][-3000:])
    if r.get("status") == "ok": print(json.dumps(r.get("result"), indent=1, ensure_ascii=False)[:20000])
    if r.get("status") != "ok": print(str(r.get("message"))[-3000:])
