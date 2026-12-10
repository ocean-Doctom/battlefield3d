import os
import re
import urllib.request

opener = urllib.request.build_opener()
opener.addheaders = [("User-Agent", "Mozilla/5.0 battlefield3d")]

def get(url):
    print("GET", url)
    return opener.open(url, timeout=60).read()

page = get("https://mint.gg/free-3d-models/download/man-in-casual-clothes")
print("bytes", len(page), "head", page[:80])
if page[:4] == b"glTF":
    dest = r"G:\2.battlefield3d\models\source\characters\casual_man.glb"
    open(dest, "wb").write(page)
    print("saved", dest)
    raise SystemExit
page = page.decode("utf-8", "replace")
open(r"G:\2.battlefield3d\models\source\characters\mint_page.html", "w", encoding="utf-8").write(page)
urls = sorted(set(re.findall(r"https?://[^\"'\s>]+\.glb", page)))
print("glb urls", urls)
hrefs = sorted(set(re.findall(r'href="([^"]+)"', page)))
for h in hrefs:
    if any(k in h.lower() for k in ("glb", "download", "file", "asset", "cdn")):
        print("href", h)
