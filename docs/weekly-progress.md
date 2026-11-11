# Weekly progress

## Week beginning 9 November 2026

| Deliverable | Status | Evidence |
|---|---|---|
| Protected Staff Area | Implemented and integration checked | Anonymous requests are challenged. Staff are denied account management. |
| Staff Portal and Delegated Account Management | Implemented, proposed additional feature | EF Core migration applied to isolated LocalDB. Authority and suspension checked. |
| Three polymorphic role layouts | Implemented and integration checked | Owner, Manager and Staff layouts rendered under their authenticated accounts. |
| Invitation-only onboarding | Implemented and integration checked | Valid acceptance, replay rejection, forged role rejection and cross-branch denial passed. |
| Ownership transfer | Implemented and integration checked | Reauthenticated Owner issues code, successor accepts, old Owner session loses access. |
| Two deployable MVC web hosts | Verified locally | Release build and independent publishing passed after moving projects into src. Published-host isolation, authorization, invitation and first-owner checks passed using a temporary database. |
| Daily progress review | Scheduled | Daily at 09:00 Asia/Singapore in the Codex app. |
| ERDv2 | Source completed | docs/ERDv2.wsd includes ownership and access entities. Visual rendering remains unverified. |

The Desktop source matched the workspace before this change. Current integration evidence comes from verification/PortalChecks, which creates and removes an isolated LocalDB database. First-owner initialization on the user's real assignment database still requires the local setup command and the user's chosen credentials.

The updated Desktop source was synchronized by relative path and SHA-256 checked against the workspace. The Desktop Release solution build completed with zero warnings and zero errors.

Owner MFA, automated invitation email, password recovery and operator recovery remain pending. Operational order/payment/session pages continue to be prototypes.

The daily review was set to 09:00 Asia/Singapore as a default because the user requested daily refresh without specifying a time.

Dependency review is separate from skill scanning. NuGet's advisory lookup flagged System.Security.Cryptography.Pkcs 9.0.11 with GHSA-2fmv-rv2c-59x7 and GHSA-846f-f764-76mx. The project now explicitly references 10.0.14. The subsequent restore returned no advisory warning.

### 11 November 2026 host split verification

- Desktop baseline dc65f56 preserves the original GitHub commit a590b2e. The feature/two-host-split worktree contains the separate web projects.
- Release solution build completed with zero warnings or errors. Each web project published independently.
- Both published hosts ran over HTTPS on loopback in Production mode. Staff sign-in and invitation route checks returned 404 on the customer host, including a POST to the staff sign-in route. The staff host rejected the customer browse route.
- The staff CLI created the first Owner in a temporary LocalDB database. A second initialization was rejected and the migration history was current. The Owner signed in successfully, and role authorization, invitations, replay rejection, transfer and suspension checks passed. The test removed its temporary database.

The three projects now live under src. Verification was rerun on 11 November 2026 against fresh publish outputs in artifacts/src-verified, with zero build warnings or errors and all portal checks passing. The five migration and snapshot files still match the Desktop baseline byte for byte. Real Owner initialization is reserved for the user to run manually.
