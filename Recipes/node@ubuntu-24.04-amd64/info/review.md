# License review of node

## What the bundle does

The newest stable Node.js (26.13.1, which is also the Lithium long-term-support line) from nodejs.org, with npm and npx (the Node.js 26 archive no longer includes corepack). It is installed in `/opt/node/<version>` with the commands `node`, `npm` and `npx` in `/usr/local/bin`. A Node.js of the same or a newer version that is already there is kept. npm installs from a registry, so without a network packages have to be brought along (`npm install ./package.tgz`).

## Where the licenses were read

Services that are not listed here take their license from the package metadata (the SPDX expression in a `.nuspec`, the repository's license or the Debian copyright file).

- **Node.js and npm**: the `LICENSE` file of the tarball, which lists the license of every bundled library (read for the components named in the table; npm is under the Artistic License 2.0, ICU under the Unicode license, minimatch under the Blue Oak Model License); none restricts commercial or government use
