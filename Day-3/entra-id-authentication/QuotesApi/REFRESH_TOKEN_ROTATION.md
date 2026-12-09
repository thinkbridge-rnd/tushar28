# Day 2 — Refresh Tokens with Rotation

## Refresh Endpoint

Implemented `POST /api/auth/refresh` with the following functionality:

- Validates refresh tokens using SHA256 hashes.
- Checks token expiration and revocation.
- Rotates refresh tokens on every successful refresh.
- Revokes the previous token and links it to its replacement.
- Detects reuse of previously replaced tokens.
- Revokes the entire token family when reuse is detected.
- Logs security events using `ILogger`.

## Reuse Detection Test

**Test sequence:**

1. Login and save refresh token A.
2. Refresh using A and receive B.
3. Refresh using B and receive C.
4. Reuse A.

**Expected result:**

- API returns `401 Unauthorized`.
- Tokens A, B and C are all revoked.
- All three tokens have the same `FamilyId`.
- A security event is logged.

**Database verification:**

| Token ID | Family ID | RevokedAt | Replaced |
|---|---|---|---|
| 2 (A) | Same | Set | Yes |
| 3 (B) | Same | Set | Yes |
| 4 (C) | Same | Set | No |

**Result:** Reuse detection successfully revoked the entire token family.

## Submission

- Refresh endpoint implementation: `Services/Auth/AuthService.cs` and `Extensions/AuthEndpoints.cs`
- Reuse detection verification: HTTP `401 Unauthorized` and database token-family verification.
