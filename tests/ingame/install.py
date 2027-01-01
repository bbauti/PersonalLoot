"""install.py <folder of zips> <profile>: a new profile with those packages, laid out as Gale and r2modman do.
Each zip is named Author-Name-1.2.3.zip, as downloaded from Thunderstore."""
import pathlib, shutil, sys, zipfile

zips, profile = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
shutil.rmtree(profile, ignore_errors=True)
for package in sorted(zips.glob("*.zip")):
    name = package.stem.rsplit("-", 1)[0]
    with zipfile.ZipFile(package) as files:
        for entry in files.namelist():
            parts = pathlib.PurePosixPath(entry.replace("\\", "/")).parts
            if entry.endswith(("/", "\\")) or ".." in parts:
                continue
            if name == "bbepis-BepInExPack":
                if parts[0] != "BepInExPack":
                    continue
                target = pathlib.Path(*parts[1:])
            else:
                inside = parts[1:] if parts[0] == "BepInEx" else parts
                kind = inside[0] if len(inside) > 1 and inside[0] in ("plugins", "patchers", "monomod", "core", "config") else None
                rest = inside[1:] if kind else inside[-1:]
                target = pathlib.Path("BepInEx", kind or "plugins", *([] if kind == "config" else [name]), *rest)
            (profile / target).parent.mkdir(parents=True, exist_ok=True)
            (profile / target).write_bytes(files.read(entry))
print(*sorted(str(f.relative_to(profile)) for f in profile.rglob("*.dll")), sep="\n")
