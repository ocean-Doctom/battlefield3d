# CC0 textures and the island tree from Poly Haven (polyhaven.com).
import json
import os
import urllib.request

ROOT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Art"
PBR = os.path.join(ROOT, "PBR")
TREE = os.path.join(ROOT, "TreeSource")
UA = "battlefield3d/1.0"

SLUGS = {
    "plaster": "worn_plaster_wall",
    "brick": "red_brick",
    "asphalt": "worn_asphalt",
    "tile": "clay_roof_tiles",
    "wood": "wood_planks",
    "concrete": "concrete_pavement",
    "metal": "rusty_metal",
}
MAPS = ("diff", "nor_gl", "rough")


def fetch(url, dest):
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    if os.path.exists(dest) and os.path.getsize(dest) > 1000:
        print("have", dest)
        return
    print("get", url)
    req = urllib.request.Request(url, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=120) as r, open(dest, "wb") as f:
        f.write(r.read())
    print(" ", os.path.getsize(dest))


def main():
    for key, slug in SLUGS.items():
        for kind in MAPS:
            url = "https://dl.polyhaven.org/file/ph-assets/Textures/jpg/2k/%s/%s_%s_2k.jpg" % (slug, slug, kind)
            name = "%s_%s.jpg" % (key, "nor" if kind == "nor_gl" else kind)
            fetch(url, os.path.join(PBR, name))
    api = "https://api.polyhaven.com/files/island_tree_02"
    req = urllib.request.Request(api, headers={"User-Agent": UA})
    with urllib.request.urlopen(req, timeout=60) as r:
        meta = json.load(r)
    pack = meta["gltf"]["2k"]["gltf"]
    fetch(pack["url"], os.path.join(TREE, "island_tree_02_2k.gltf"))
    for rel, info in pack["include"].items():
        fetch(info["url"], os.path.join(TREE, rel.replace("/", os.sep)))
    print("download done")


if __name__ == "__main__":
    main()
