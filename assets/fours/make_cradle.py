"""Makes hwc_cradle.bundle (embedded into HandleWithCare.dll): the cradle pose (our own, generated) out of Manabound's bundle, under its own
internal name - Unity refuses to load two bundles with the same one, and both mods may be installed.
Run with a Python that has UnityPy:  python -I make_bundle.py <manabound.bundle> <hwc_cradle.bundle>"""
import sys, hashlib, UnityPy
src, dst = sys.argv[1:3]
env = UnityPy.load(src)
bf = next(iter(env.files.values()))
name = "hwc_cradle.bundle"
cab = "CAB-" + hashlib.md5(name.encode()).hexdigest()
assert len(bf.files) == 1
old = next(iter(bf.files)); sf = bf.files.pop(old); bf.files[cab] = sf
sf.name = cab
drop = [i for i, o in sf.objects.items() if o.type.name == "AnimationClip" and o.peek_name() != "manabound_cradle"]
for i in drop: del sf.objects[i]
for o in list(sf.objects.values()):
    if o.type.name != "AssetBundle": continue
    t = o.read_typetree()
    t["m_Name"] = t["m_AssetBundleName"] = name
    t["m_PreloadTable"] = [p for p in t["m_PreloadTable"] if p["m_PathID"] not in drop]
    t["m_Container"] = [(k, v) for k, v in t["m_Container"] if v["asset"]["m_PathID"] not in drop]
    n = 0
    for k, v in t["m_Container"]:
        i = next(j for j, p in enumerate(t["m_PreloadTable"]) if p["m_PathID"] == v["asset"]["m_PathID"])
        v["preloadIndex"], v["preloadSize"] = i, 1
    o.save_typetree(t)
sf.mark_changed() if hasattr(sf, "mark_changed") else None
open(dst, "wb").write(bf.save(packer="lz4"))
print(old, "->", cab, "dropped", len(drop))
