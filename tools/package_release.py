"""python -I tools/package_release.py [extra dotnet build arguments, e.g. -p:GameManaged=... -p:Profile=...]
Builds the mod in Release, checks the DLL has no test code, then makes the Thunderstore-format package
release/CosmeticsAsScrap-<version>.zip (manifest, icon, README, CHANGELOG, LICENSE, CREDITS, DLL) and checks it.
It never posts anything."""
import json, os, re, struct, subprocess, sys, zipfile

R = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
at = lambda *p: os.path.join(R, *p)
src = at("src", "CosmeticsAsScrap")
ts = lambda name: at("thunderstore", name)
version = re.search(r"<Version>([0-9.]+)</Version>", open(os.path.join(src, "CosmeticsAsScrap.csproj"), encoding="utf-8").read()).group(1)
assert f'Version = "{version}"' in open(os.path.join(src, "Plugin.cs"), encoding="utf-8").read(), "Plugin.cs has another version"
manifest = json.load(open(ts("manifest.json"), encoding="utf-8"))
assert manifest["version_number"] == version, "manifest.json has another version"
assert re.fullmatch(r"[A-Za-z0-9_]+", manifest["name"]), "manifest name: letters, digits and _ only"
assert len(manifest["description"]) <= 250, len(manifest["description"])
for key in ("name", "version_number", "website_url", "description", "dependencies"):
    assert key in manifest, "manifest.json has no " + key
assert re.search(rf"^## {re.escape(version)}$", open(ts("CHANGELOG.md"), encoding="utf-8").read(), re.M), "no changelog entry for " + version
with open(ts("icon.png"), "rb") as f:
    head = f.read(24)
    assert head[:8] == b"\x89PNG\r\n\x1a\n" and struct.unpack(">II", head[16:24]) == (256, 256), "the icon must be a 256x256 PNG"

dll = os.path.join(src, "bin", "Release", "netstandard2.1", "CosmeticsAsScrap.dll")
subprocess.run(["dotnet", "build", "-c", "Release", src, "-v", "q", "-nologo"] + sys.argv[1:], check=True)

# No test harness in a release build (the self-test is Debug-only).
ilspy = os.path.join(os.path.expanduser("~"), ".dotnet", "tools", "ilspycmd")
code = subprocess.run([ilspy, dll], capture_output=True, text=True, encoding="utf-8")
assert code.returncode == 0 and "class Plugin" in code.stdout, "ilspycmd could not decompile the DLL: " + code.stderr[-300:]
assert f'Version = "{version}"' in code.stdout, "the DLL is not version " + version
found = sorted(set(re.findall(r"SelfTest|LanTest|CASL|StartIfAsked|CosmeticsAsScrap\.Tests", code.stdout)))
assert not found, "the release DLL has test code in it: " + ", ".join(found)
print("no test code in the release DLL")

os.makedirs(at("release"), exist_ok=True)
out = at("release", f"CosmeticsAsScrap-{version}.zip")
plugin_path = "BepInEx/plugins/CosmeticsAsScrap/CosmeticsAsScrap.dll"
with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
    for name in ("manifest.json", "icon.png", "README.md", "CHANGELOG.md"): z.write(ts(name), name)
    z.write(at("LICENSE"), "LICENSE")
    z.write(at("CREDITS.md"), "CREDITS.md")
    z.write(dll, plugin_path)
expected = {"manifest.json", "icon.png", "README.md", "CHANGELOG.md", "LICENSE", "CREDITS.md", plugin_path}
with zipfile.ZipFile(out) as z:
    assert set(z.namelist()) == expected, z.namelist()   # nothing from the game or other mods
    json.loads(z.read("manifest.json").decode("utf-8"))   # valid JSON, no BOM
    for i in z.infolist():
        print("  ", i.filename, i.file_size)
        data = z.read(i).lower()
        for word in (b"is" + b"abe", b"ix" + b"ora", b"herr" + b"ick", b"sky" + b"faller", b"per" + b"dix", b"us" + b"ers\\", b"us" + b"ers/"):
            assert word not in data and word.decode().encode("utf-16-le") not in data, (i.filename, "contains a private word")
print("PACKAGE", out, os.path.getsize(out) // 1024, "KB; description", len(manifest["description"]), "characters")
