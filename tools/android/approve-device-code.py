"""Approves the device code of an unattended tour as the dedicated tour account.

A K7TourSignIn=account APK opens the device-link page and logs its code as the K7-Startup
marker TourServer-device-code-<code>. This script waits for that marker in the logcat file,
signs in on the server's sign-in page as K7_TOUR_USERNAME / K7_TOUR_PASSWORD and approves the
code on /connect/verify, as a person would on the /link page. The account must not use 2FA.

Usage: python approve-device-code.py SERVER LOGCAT_FILE [TIMEOUT_SECONDS]
Never prints the password.
"""

import html.parser
import http.cookiejar
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

MARKER = re.compile(r"TourServer-device-code-([A-Za-z0-9-]+)")


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class SignInForm(html.parser.HTMLParser):
    """Collects the hidden fields of the sign-in form (handler and antiforgery token)."""

    def __init__(self) -> None:
        super().__init__()
        self.fields: dict[str, str] = {}

    def handle_starttag(self, tag, attrs):
        if tag != "input":
            return
        attributes = dict(attrs)
        if attributes.get("type") == "hidden" and attributes.get("name"):
            self.fields[attributes["name"]] = attributes.get("value") or ""


def wait_for_code(logcat: str, timeout: int) -> str | None:
    deadline = time.time() + timeout
    while time.time() < deadline:
        if os.path.exists(logcat):
            with open(logcat, encoding="utf-8", errors="replace") as log:
                codes = MARKER.findall(log.read())
            if codes:
                return codes[-1]
        time.sleep(3)
    return None


def send(opener, url: str, data: dict[str, str] | None = None):
    body = urllib.parse.urlencode(data).encode() if data is not None else None
    request = urllib.request.Request(url, data=body, headers={"User-Agent": "K7-NativeAOT-check"})
    try:
        return opener.open(request, timeout=30)
    except urllib.error.HTTPError as error:
        # 3xx come here because redirects are not followed.
        return error


def main() -> int:
    server = sys.argv[1].rstrip("/")
    logcat = sys.argv[2]
    timeout = int(sys.argv[3]) if len(sys.argv) > 3 else 600
    username = os.environ.get("K7_TOUR_USERNAME", "")
    password = os.environ.get("K7_TOUR_PASSWORD", "")
    if not username or not password:
        print("K7_TOUR_USERNAME / K7_TOUR_PASSWORD not set")
        return 1

    code = wait_for_code(logcat, timeout)
    if code is None:
        print(f"No TourServer-device-code marker within {timeout}s")
        return 1
    print(f"Device code {code}")

    jar = http.cookiejar.CookieJar()
    opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar), NoRedirect())

    page = send(opener, f"{server}/sign-in")
    form = SignInForm()
    form.feed(page.read().decode("utf-8", errors="replace"))
    if "__RequestVerificationToken" not in form.fields:
        print(f"Sign-in page has no antiforgery token (HTTP {page.status})")
        return 1

    fields = dict(form.fields)
    fields.update({"Input.Username": username, "Input.Password": password, "ReturnUrl": "/"})
    signed_in = send(opener, f"{server}/sign-in", fields)
    location = signed_in.headers.get("Location") or ""
    if signed_in.status not in (301, 302, 303) or "/sign-in" in location:
        reason = "two-factor" if "two-factor" in location else "lockout" if "lockout" in location else "invalid credentials"
        print(f"Sign-in failed: HTTP {signed_in.status}, {reason}")
        return 1
    print("Signed in")

    approved = send(opener, f"{server}/connect/verify", {"user_code": code, "target_user_id": ""})
    location = approved.headers.get("Location") or ""
    if "approved=true" not in location:
        print(f"Approval failed: HTTP {approved.status}, Location {location}")
        return 1

    print("Device code approved")
    return 0


if __name__ == "__main__":
    sys.exit(main())
