# Day 3 — Wire Entra ID as the Identity Provider

## Implementation

Extended the existing QuotesApi JWT authentication to support Microsoft Entra ID alongside custom JWT authentication.

Implemented:
- Microsoft Entra ID JWT Bearer authentication.
- Existing custom JWT authentication preserved.
- `AddPolicyScheme` for automatic issuer-based authentication selection.
- Protected Quotes API endpoints.

**Implementation:** [Program.cs](./QuotesApi/Program.cs)

## Entra ID Configuration

| Setting | Value |
|---|---|
| Tenant ID | `eb85a180-65fd-4801-8443-0207a211d625` |
| API Client ID | `55d5b075-ef95-4163-b68c-a2c608d2d8a5` |
| Audience | `55d5b075-ef95-4163-b68c-a2c608d2d8a5` |
| Scope | `api://55d5b075-ef95-4163-b68c-a2c608d2d8a5/access_as_user` |

## Authentication Tests

Endpoint: `GET /api/quotes`

### 1. Request without authentication

**Command:**

```powershell
curl.exe -i "http://localhost:5139/api/quotes"
```

**Output:**

```http
HTTP/1.1 401 Unauthorized
Content-Length: 0
WWW-Authenticate: Bearer
```

### 2. Request with Custom JWT

**Command:**

```powershell
curl.exe -i "http://localhost:5139/api/quotes" `
  -H "Authorization: Bearer YOUR-CUSTOM-JWT"
```

**Output:**

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
```

The API returned the list of quotes successfully.

### 3. Request with Microsoft Entra JWT

**Obtain access token:**

```powershell
$token = az account get-access-token `
  --scope "api://55d5b075-ef95-4163-b68c-a2c608d2d8a5/access_as_user" `
  --tenant "eb85a180-65fd-4801-8443-0207a211d625" `
  --query accessToken -o tsv
```

**API request:**

```powershell
curl.exe -i "http://localhost:5139/api/quotes" `
  -H "Authorization: Bearer $token"
```

**Output:**

```http
HTTP/1.1 200 OK
Content-Type: application/json; charset=utf-8
```

The API returned the list of quotes successfully using the Entra-issued access token.

## Test Summary

| Authentication scenario | HTTP Status | Result |
|---|---:|---|
| No token | 401 | Passed |
| Custom JWT | 200 | Passed |
| Entra JWT | 200 | Passed |

## Conclusion

Successfully integrated Microsoft Entra ID authentication into the existing ASP.NET Core API while preserving custom JWT authentication.

Implemented issuer-based authentication selection using `AddPolicyScheme` and verified both authentication providers against a protected endpoint.