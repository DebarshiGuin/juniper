"""Build the app, start fresh local instances, then exercise the public and staff APIs."""
import datetime
import hashlib
import http.cookiejar
import json
import os
from concurrent.futures import ThreadPoolExecutor
from contextlib import contextmanager
from pathlib import Path
import secrets
import socket
import sqlite3
import subprocess
import tempfile
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
PASSWORD = secrets.token_hex(20)

class Client:
    def __init__(self, url):
        self.base = url + "/api/"
        self.http = urllib.request.build_opener(urllib.request.ProxyHandler({}),
            urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))

    def call(self, route, payload=None, code=200, header=True):
        headers = {"Content-Type": "application/json"}
        if header:
            headers["X-Staff-Request"] = "1"
        data = None if payload is None else json.dumps(payload).encode()
        req = urllib.request.Request(self.base + route, data, headers)
        try:
            response = self.http.open(req, timeout=10)
        except urllib.error.HTTPError as err:
            response = err
        with response:
            result = json.loads(response.read() or b"{}")
            assert code is None or response.status == code, (route, response.status, result)
            assert "no-store" in response.headers.get("Cache-Control", "")
            return result if code is not None else (response.status, result)

@contextmanager
def app(database, demo=False, port=None):
    if port is None:
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
    url = "http://127.0.0.1:" + str(port)
    env = dict(os.environ, Staff__Username="staff", Staff__Password=PASSWORD,
               DatabaseProvider="Sqlite", Demo__Enabled=str(demo), SecureCookies="false",
               ConnectionStrings__Bookings="Data Source=" + str(database))
    process = subprocess.Popen(["dotnet", "bin/Release/net10.0/Juniper.dll", "--urls", url],
        cwd=ROOT, env=env, stdout=subprocess.DEVNULL)
    try:
        for _ in range(150):
            if process.poll() is not None:
                raise RuntimeError("Server exited during startup")
            try:
                Client(url).call("catalog")
                break
            except urllib.error.URLError:
                time.sleep(.2)
        else:
            raise RuntimeError("Server failed to start")
        yield url
    finally:
        process.terminate()
        process.wait(timeout=15)

def verify(url, db, demo):
    user, admin, guest = (Client(url) for _ in range(3))
    ist = datetime.timezone(datetime.timedelta(hours=5, minutes=30))
    before = datetime.datetime.now(ist).date()
    catalog = user.call("catalog")
    today = datetime.date.fromisoformat(catalog["today"])
    assert before <= today <= datetime.datetime.now(ist).date()
    assert catalog["lastDate"] == str(today + datetime.timedelta(days=30))
    assert catalog["demo"] == demo and catalog["timezone"] == "Asia/Kolkata"
    assert len(catalog["services"]) == len(catalog["providers"]) == 3
    date = datetime.date.fromisoformat(catalog["today"]) + datetime.timedelta(days=7)
    while date.weekday() >= 5:
        date += datetime.timedelta(days=1)
    slots = f"availability?providerId=2&date={date}"
    times = user.call(slots)["slots"]
    assert len(times) == 16
    assert times[0]["startsAt"] == f"{date}T09:00:00"
    assert times[-1]["startsAt"] == f"{date}T16:30:00"
    time1 = times[0]["startsAt"]
    request = dict(providerId=2, serviceId=3, startsAt=time1,
                   customerName="Diya Mukherjee", email="visitor@example.com")
    user.call("bookings", {**request, "startsAt": str(date)+"T12:15:00"}, 400)
    user.call("bookings", {**request, "email": "invalid"}, 400)
    query = f"staff/appointments?from={date}&to={date}&status=active"
    user.call(query, code=401)
    credentials = {"username":"staff", "password":PASSWORD}
    admin.call("staff/login", credentials, 400, False)
    admin.call("staff/login", credentials)
    if demo:
        guest.call("staff/demo", {})
    else:
        guest.call("staff/demo", {}, 404)
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(lambda _: Client(url).call("bookings", request, None), range(2)))
    assert sorted(code for code, _ in results) == [201,409]
    ref = next(v["reference"] for code,v in results if code == 201)
    assert len(ref) == 32
    with sqlite3.connect(db) as connection:
        digest = connection.execute("SELECT Digest FROM Reservations WHERE Email=?", (request["email"],)).fetchone()[0]
        assert digest == hashlib.sha256(ref.encode()).hexdigest().upper()
    assert not user.call(slots)["slots"][0]["available"]
    visit = admin.call(query)["appointments"][0]
    assert visit["customerName"] == request["customerName"]
    assert ref not in json.dumps(visit) and digest not in json.dumps(visit)
    if demo:
        data = guest.call(query)["appointments"][0]
        assert not data["email"] and data["customerName"] != visit["customerName"]
        guest.call(f"staff/appointments/{visit['id']}/cancel", {}, 404)
    block = dict(providerId=2, startsAt=time1, reason="Internal meeting")
    admin.call("staff/blocks", block, 409)
    for _ in range(2):
        user.call("bookings/cancel", dict(reference=ref))
    assert user.call(slots)["slots"][0]["available"]
    saved = admin.call("staff/blocks", block, 201)
    user.call("bookings", request, 409)
    admin.call(f"staff/blocks/{saved['id']}/release", {})
    with ThreadPoolExecutor(2) as pool:
        a = pool.submit(admin.call, "staff/blocks", block, None)
        b = pool.submit(user.call, "bookings", request, None)
        assert sorted([a.result()[0], b.result()[0]]) == [201,409]
    admin.call("staff/logout", {})
    admin.call(query, code=401)
    print("Passed", "demo" if demo else "standard", "API and database checks")

if __name__ == "__main__":
    subprocess.run(["dotnet","build","-c","Release"], cwd=ROOT, check=True)
    with tempfile.TemporaryDirectory() as tmp:
        for mode in (False, True):
            path = Path(tmp) / f"test-{mode}.db"
            with app(path, mode) as url:
                verify(url, path, mode)
