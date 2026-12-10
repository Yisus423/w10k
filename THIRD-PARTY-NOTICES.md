# Third-party notices

W10k is MIT-licensed (see LICENSE). It bundles third-party binaries that keep
their own licenses.

## gitstatusd (GitStatus)

W10k runs `gitstatusd` as a **separate process** and talks to it over
stdin/stdout pipes. It is never linked into W10k; the two are independent
programs (mere aggregation).

- Project: https://github.com/romkatv/gitstatus
- Version bundled: v1.5.1
- License: GNU General Public License v3.0
- Bundled path: `gitstatusd/usr/bin/gitstatusd.exe`
- Source: https://github.com/romkatv/gitstatus (build from the v1.5.1 tag)

Because the binary is redistributed, the GPL-3.0 license text and the
corresponding source are available at the project URL above. You may also
replace the bundled binary with your own build in the same path.

## MSYS2 runtime (msys-2.0.dll)

The Windows gitstatusd build requires the MSYS2 runtime.

- Project: https://www.msys2.org/
- License: GNU General Public License v3.0
- Bundled path: `gitstatusd/usr/bin/msys-2.0.dll`
