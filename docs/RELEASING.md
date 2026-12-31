# Releasing

Only the owner decides to release. Everything after the tag is automatic.

## Windows, on GitHub

1. On `main`, with CI green: set `<Version>` in `src/LayoutFixer.App/LayoutFixer.App.csproj`.
2. In `CHANGELOG.md` rename "Unreleased" to `## x.y.z (date)`. That section becomes the release notes.
3. If the hook, typing, password or focus code changed: run `tools/run-live.ps1` and the matching parts of `tests/manual/CHECKLIST.md`.
4. Commit, then `git tag vx.y.z` and `git push origin main vx.y.z`.
5. `release.yml` tests, builds, installs, starts and removes the app, writes checksums, signs a build statement and publishes.
6. Afterwards download the installer from the release page and check it:
   `gh attestation verify Joya-layoutfixer-Setup.exe --repo sassongal/joya-layoutfixer`

The installer is not code-signed, so Windows shows a warning. See the roadmap.

## Microsoft Store

- The `store-package` job in CI builds, installs and starts the package on every push. Download it from the run, or build it with
  `store/build-msix.ps1`.
- Texts, keywords, answers and the reason for full trust: [store/LISTING.md](../store/LISTING.md).
- The identity in `store/AppxManifest.xml` is replaced by the real one at build time. Microsoft signs the package.
- Upload in Partner Center, product `9P5J71MZL0RK`. Submitting for certification is the owner's action.
- The privacy policy linked from the Store is `PRIVACY.md` on `main`. If the app starts reading or keeping anything new, that file and the Store
  answers change first.

## Mac

`mac/build.sh` makes `artifacts/mac/Joya-layoutfixer-mac.zip` for Apple silicon and Intel. CI makes the same file on every push.

Without a certificate it is signed "for this computer only": others must allow it by hand, and **macOS asks for the Accessibility permission again after
every update**. For a public release:

1. A "Developer ID Application" certificate in the keychain, then `JOYA_SIGN_IDENTITY="Developer ID Application: …" mac/build.sh`.
2. `xcrun notarytool submit artifacts/mac/Joya-layoutfixer-mac.zip --keychain-profile … --wait`
3. `xcrun stapler staple artifacts/mac/Joya-layoutfixer.app`, then zip it again.

The Mac App Store is untested, see [decision 6](decisions/0006-mac-shared-engine.md). Certificates and passwords stay with the owner and never enter the repo or a log.
