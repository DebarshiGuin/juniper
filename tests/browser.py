"""Exercise the two user roles on a disposable localhost demo."""
import datetime as dt
import os
import tempfile
from integration import app, PASSWORD
from pathlib import Path
from playwright.sync_api import sync_playwright, expect


errors = []
output = os.getenv("SCREEN_DIR")
axe = os.getenv("AXE_PATH")

def check(page, label):
    page.evaluate("document.fonts.ready")
    assert page.evaluate("document.documentElement.scrollWidth<=innerWidth"), label
    if output:
        page.screenshot(path=str(Path(output) / (label + ".png")),
                        full_page=label.startswith(("booking", "dashboard", "availability")))
    if axe:
        if not page.evaluate("typeof axe !== 'undefined'"):
            page.evaluate(Path(axe).read_text() + "\n;true")
        issues = page.evaluate("""async () => (await axe.run({runOnly:{type:'tag',
            values:['wcag2a','wcag2aa','wcag21a','wcag21aa']}})).violations.map(
            v=>[v.id,v.nodes.map(n=>n.target)])""")
        if issues:
            errors.append((label, issues))
    print("Checked", label, flush=True)

def journey(browser, width, height):
    page = browser.new_page(bypass_csp=bool(axe), viewport=dict(width=width, height=height), locale="en-IN",
                            timezone_id="Asia/Kolkata" if width == 1440 else "Pacific/Honolulu",
                            permissions=["clipboard-read", "clipboard-write"])
    page.set_default_timeout(6000)
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.on("console", lambda m: errors.append(m.text) if m.type == "error" else None)
    page.on("response", lambda r: errors.append(r.status) if r.status >= 500 else None)
    catalog = page.request.get(base + "/api/catalog").json()
    assert catalog["demo"], "Use a new instance with Demo__Enabled=true"
    date = dt.date.fromisoformat(catalog["today"]) + dt.timedelta(days=4)
    while date.weekday() > 4:
        date += dt.timedelta(days=1)
    date = str(date)
    key = str(width)
    page.goto(base, wait_until="networkidle")
    expect(page.locator("#next")).to_contain_text("IST")
    assert catalog["timezone"] == "Asia/Kolkata"
    check(page, "home"+key)
    page.get_by_role("link", name="Explore services").click()
    page.locator("summary").first.click()
    check(page, "services"+key)
    page.locator("#services article a").nth(1).click()
    expect(page.locator("#service")).to_have_value("2")
    page.goto(base+"/#team")
    check(page, "team"+key)
    page.locator("#advisors article a").last.click()
    expect(page.locator("#provider")).to_have_value("3")
    page.goto(base+"/#about")
    check(page, "about"+key)
    page.get_by_role("link", name="Try booking").click()
    with page.expect_response(lambda r: "/availability?" in r.url and date in r.url):
        page.get_by_label("Date", exact=True).fill(date)
    page.locator("#times button:enabled").first.press("Enter")
    page.get_by_label("Full name").fill("Aditi Roy")
    page.get_by_label("Email address").fill("aditi@example.com")
    expect(page.locator("#hour")).to_have_text("9:00 am IST")
    selected_day = dt.date.fromisoformat(date)
    expect(page.locator("#when")).to_contain_text(f"{selected_day.day} ")
    assert str(selected_day.year) in page.locator(".date-display").first.get_attribute("data-formatted-date")
    check(page, "booking"+key)
    page.get_by_role("button", name="Confirm booking").click()
    page.get_by_role("button", name="Copy reference").click()
    reference = page.locator("#reference").input_value()
    assert len(reference) == 32
    expect(page.locator("#copied")).to_have_text("Reference copied.")
    expect(page.locator("#summary")).to_contain_text("9:00 am IST")
    check(page, "receipt"+key)
    if width < 821:
        page.get_by_role("button", name="Toggle navigation").click()
    page.locator("nav").get_by_text("Manage booking").click()
    page.get_by_label("Booking reference", exact=True).fill(reference)
    page.get_by_role("button", name="Cancel appointment").click()
    expect(page.locator("#result")).to_contain_text("cancelled")
    check(page, "manage"+key)
    page.get_by_role("link", name="Staff workspace").click()
    expect(page.locator("#enter")).to_be_enabled()
    check(page, "login"+key)
    if width == 1440:
        page.get_by_label("Password").fill(PASSWORD)
        page.get_by_role("button", name="Sign in").click()
    else:
        page.get_by_role("button", name="Try the staff demo").click()
    expect(page.locator("#rows tr").first).to_be_visible()
    page.reload(wait_until="networkidle")
    expect(page.locator("#rows tr").first).to_be_visible()
    expect(page.locator("#desk .row").first).to_contain_text("Indian Standard Time")
    check(page, "dashboard"+key)
    page.locator("#status").select_option("active")
    with page.expect_response(lambda r: "status=active" in r.url):
        page.get_by_role("button", name="Apply filters").click()
    page.locator("#rows button").first.click()
    page.get_by_role("button", name="Keep session").click()
    page.locator("#rows button").first.click()
    page.get_by_role("button", name="Cancel appointment").click()
    expect(page.locator("#check")).to_be_hidden()
    page.get_by_role("button", name="Advisor availability").click()
    with page.expect_response(lambda r: "blocks?" in r.url and date in r.url):
        page.get_by_label("Date", exact=True).fill(date)
    page.locator("#times button:enabled").first.click()
    if width == 1440:
        page.get_by_label("Internal reason").fill("Team planning")
    page.get_by_role("button", name="Block selected time").click()
    release = page.get_by_role("button", name="Release")
    expect(release).to_be_visible()
    check(page, "availability"+key)
    release.click()
    expect(page.locator("#blockMsg")).to_have_text("Time released.")
    page.get_by_role("button", name="Sign out").click()
    expect(page.locator("#login")).to_be_visible()
    page.close()

with tempfile.TemporaryDirectory() as scratch, app(Path(scratch) / "browser.db", True) as base, sync_playwright() as engine:
    chromium = engine.chromium.launch(executable_path=os.getenv("CHROME_PATH"))
    for size in [(1440, 900), (390, 844)]:
        journey(chromium, *size)
    chromium.close()
assert not errors, errors
print("Both browser journeys passed.")
