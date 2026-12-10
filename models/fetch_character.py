import json
import os
import urllib.request

DEST = r"G:\2.battlefield3d\models\source\characters\Soldier.glb"
opener = urllib.request.build_opener()
opener.addheaders = [("User-Agent", "battlefield3d/1.0")]

def get(url):
    return opener.open(url, timeout=40).read()

listing = json.loads(get("https://api.github.com/repos/mrdoob/three.js/contents/examples/models/gltf?ref=dev"))
names = [x["name"] for x in listing]
print("gltf entries", names)
candidates = [n for n in names if any(k in n.lower() for k in ["soldier", "xbot", "man", "human", "robot"])]
print("candidates", candidates)
item = next(x for x in listing if x["name"] == "Soldier.glb")
os.makedirs(os.path.dirname(DEST), exist_ok=True)
data = get(item["download_url"])
open(DEST, "wb").write(data)
print("saved", len(data), DEST)
