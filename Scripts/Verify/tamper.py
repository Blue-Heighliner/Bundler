# Makes a damaged or forged copy of a small bundle, to check inside the test VM that Bundler refuses it.
#   tamper.py forged|swapped|added|unsigned|old SOURCE TARGET
# forged: the install script is replaced and SHA256SUMS updated to match, as someone changing a bundle on purpose would.
# swapped: a payload file is changed. added: a file is put in. unsigned: no signature. old: no manifest and no signature, like the
# files of older builds.
import hashlib
import io
import os
import sys
import tarfile

mode, source, target = sys.argv[1:4]
with tarfile.open(source) as archive:
    entries = [(member.name, member.mode, archive.extractfile(member).read()) for member in archive.getmembers() if member.isreg()]

if mode == "forged":
    entries = [(name, bits, data + b"forged" if name == "script/install.dll" else data) for name, bits, data in entries]
    changed = next(data for name, _, data in entries if name == "script/install.dll")
    sums = next(data for name, _, data in entries if name == "SHA256SUMS").decode()
    sums = "".join(f"{hashlib.sha256(changed).hexdigest()}  ./script/install.dll\n" if line.endswith("  ./script/install.dll\n") else line for line in sums.splitlines(True))
    entries = [(name, bits, sums.encode() if name == "SHA256SUMS" else data) for name, bits, data in entries]
elif mode == "swapped":
    victim = next(name for name, _, _ in entries if name.startswith("payload/"))
    entries = [(name, bits, data + b"swapped" if name == victim else data) for name, bits, data in entries]
elif mode == "added":
    entries.append(("script/added.dll", 0o644, b"added"))
elif mode == "unsigned":
    entries = [entry for entry in entries if entry[0] != "SHA256SUMS.sig"]
elif mode == "old":
    entries = [entry for entry in entries if entry[0] not in ("manifest.json", "SHA256SUMS.sig")]
else:
    sys.exit(f"unknown mode {mode}")

os.makedirs(os.path.dirname(target), exist_ok=True)
with tarfile.open(target, "w", format=tarfile.PAX_FORMAT) as archive:
    for name, bits, data in entries:
        member = tarfile.TarInfo(name)
        member.size = len(data)
        member.mode = bits
        archive.addfile(member, io.BytesIO(data))
