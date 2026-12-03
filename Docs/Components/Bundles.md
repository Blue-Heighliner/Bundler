# Bundles

Covers `IBundle`, `BundleCatalog`, `BundleEngine`, `BundleArchive`, `BundleFiles`, `BundleInfo` and `BundleSigning`: how a bundle is known, how it becomes a file and how a file becomes an install. Every bundle is a recipe (see Recipes); there are no bundles built into Bundler.

## What the catalog knows

`IBundle` is only what the lists need: name, description, target, order and requirements. `BundleCatalog` merges the bundles of recipes and bundle files (`ScriptedBundles`) with `LegacyBundle` entries: a name without `@` in the records that is installed or has an `uninstall.sh` belongs to an install an older Bundler build made when bundles were built in. A legacy bundle can only be uninstalled, by running that recorded script; for one whose install recorded no script the uninstall says that this build cannot remove it. Entries are ordered by `Order`, which is also the order `build all` and requirement installs use.

## The file

A bundle file is a pax tar named `<id>.bundle`. The first entry is `bundle.info` (name, build time, components; a bundle has no version of its own), the second `SHA256SUMS` (`hash  ./path`), the third `SHA256SUMS.sig`, then the payload. Putting the metadata first lets `list` read a multi-gigabyte file by reading only its first few entries.

## Signatures

`SHA256SUMS` lists every other file but the signature, so signing it covers the whole bundle. `SHA256SUMS.sig` is two lines: the fingerprint of the signing key (SHA-256 of its public half) and an ECDSA P-384 signature over the checksums. The fingerprint only picks which trusted key to check with. Each computer has one signing key, made at its first use and trusted by itself, so a build computer's own bundles verify.

A public key file is the PEM key after a `name:` line. The name is a label that nothing is decided by: it is cleaned of anything but letters, digits, spaces, dots, dashes and underscores (it also names the file in the trusted folder), and the bundle's signature does not carry one, since a bundle could claim any. This computer's key is named after the computer until renamed.

A bundle whose signature does not verify keeps its row, with the reason in `SignatureWarning`. A file that cannot be installed at all (no manifest, a name that is not an id) is reported by `Unusable` with the reason: without that, the files of older builds would just be missing from the list. Both front ends show both.

## Parts

A build can take a size limit (`--max-size`, or the Max file size box in the window; at least 1 MB). A bundle that fits is still the single file. A bigger one is cut at the byte level into `<id>.bundle.001`, `.002`, ... (three digits), every part exactly the limit except the last. The same tar is written either way, through a write stream that rolls over to the next part, so no full-size temporary copy is made. Reading goes through a seekable stream that concatenates the parts.

The Bundles folder is searched for the single file and for numbered parts; the newest wins. A gap in the numbering, a middle part shorter than the first or a last part bigger than the first marks the bundle incomplete, and install refuses it before changing anything. Writing uses `.partial` names and moves them into place only after the whole tar is written, so a failed build leaves the previous files intact. A bundle whose rebuilt content is identical to the file is not rewritten; if the file is not laid out for the requested limit it is re-cut from the existing files without downloading again, which matters for the 18.7 GB model bundle.

## Build and replace

Build runs the recipe into a staging folder (downloads that must survive a failure are kept in the cache, not in staging), checksums the payload and compares with the checksums in the existing file: equal and signed by this computer means the file stays, anything else means it is replaced.

Install takes the file of the bundle. An installed bundle is skipped with a note to reinstall it. Reinstall checks everything before it changes anything (every file must be there, no other installed bundle may need one that is removed), asks once, uninstalls the ticked bundles that are installed (dependents first) and installs all of them in dependency order.

## Install flow

1. Plan: the requested bundles plus the missing bundles they require, requirements first; every file must exist and fit the computer.
2. Confirm (the command line asks, the window has already asked). Then, for the bundles that will be installed whose signature does not verify, warn and ask again through `RunOptions.ConfirmUnverified`; with nobody to ask they are refused. Only the front of a file is read for this, so a reinstall asks before it removes anything.
3. Per bundle: check free space in the unpack folder, extract with a path-safety check into a folder only root can enter, check that the unpacked checksums carry a trusted signature, or have exactly the problem that was accepted for this bundle, and then every file against them (a missing, changed or unlisted file fails), open the folder, run the install script of the bundle (saved with the records first), record the accounts, delete the unpacked copy.
4. A file that does not match its checksums aborts before anything on the computer is changed, whatever was accepted. Nothing from a bundle runs before its checksums pass and its signature is verified or its warning accepted.

Uninstall refuses while an installed bundle requires the target, removes dependents first when several are named and runs the script saved by the install, so it never consults the bundle file or the running Bundler's rules. A script that fails leaves the records in place so the uninstall can be repeated.
