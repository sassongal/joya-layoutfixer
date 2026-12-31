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

`mac/build.sh` makes `artifacts/mac/Joya-layoutfixer-mac.zip` for Apple silicon and Intel, signed for that computer only. Others must allow such a build by
hand, and macOS asks for the Accessibility permission again after every update. So a release carries the Mac app only when it is signed.

`mac/sign.sh` signs it with the owner's Developer ID and has Apple check it. The `Mac, signed` workflow does that for every release tag, and by hand from the
Actions page. It then types with the signed app before handing it over. It needs five repository secrets (Settings → Secrets and variables → Actions) and
skips the Mac app until they are set:

| Secret | What |
|---|---|
| `MAC_CERT_P12_BASE64` | The "Developer ID Application" certificate **with its private key**, exported from Keychain Access as `.p12`, then `base64 -i cert.p12 \| pbcopy` |
| `MAC_CERT_PASSWORD` | The password chosen when exporting it |
| `APPLE_ID` | The email of the Apple developer account |
| `APPLE_APP_SPECIFIC_PASSWORD` | Made at account.apple.com → Sign-In and Security → App-Specific Passwords |
| `APPLE_TEAM_ID` | The ten characters in brackets at the end of the certificate's name |

The owner sets these. Nobody else sees them, and no agent asks for them or types them. The private key exists only on the computer where the certificate request
was made; the `.cer` file from Apple does not contain it.

Without GitHub: on a Mac that has the certificate, run `xcrun notarytool store-credentials joya` once, then `mac/build.sh && mac/sign.sh`.

The Mac App Store is untested, see [decision 6](decisions/0006-mac-shared-engine.md).
