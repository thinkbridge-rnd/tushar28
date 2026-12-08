# Day 2 — JWT Authentication & Authorization

## Login Endpoint

`POST /api/auth/login`

```csharp
group.MapPost("/login", async (
    [FromBody] LoginRequest request,
    IAuthService authService) =>
{
    if (string.IsNullOrWhiteSpace(request.Email) ||
        string.IsNullOrWhiteSpace(request.Password))
    {
        return Results.BadRequest(new
        {
            message = "Email and password are required."
        });
    }

    var result = await authService.LoginAsync(request);

    if (result is null)
        return Results.Unauthorized();

    return Results.Ok(result);
})
.WithName("Login")
.WithTags("Authentication");
```

## Authentication Tests

### 1. POST without token

**Request:**

```powershell
curl.exe -i -X POST "http://localhost:5139/api/quotes" -H "Content-Type: application/json" -d '{"author":"Test User","text":"JWT authentication test"}'
```

**Response:**

```http
HTTP/1.1 401 Unauthorized
WWW-Authenticate: Bearer
Content-Length: 0
```

**Result:** Passed.

### 2. POST with valid token

**Get access token:**

```powershell
$body = @{
    email = "admin@example.com"
    password = "Admin@123"
} | ConvertTo-Json

$login = Invoke-RestMethod -Method POST -Uri "http://localhost:5139/api/auth/login" -ContentType "application/json" -Body $body

$token = $login.access_token
```

**Create quote:**

```powershell
curl.exe -i -X POST "http://localhost:5139/api/quotes" -H "Content-Type: application/json" -H "Authorization: Bearer $token" --data-raw '{"author":"Test User","text":"JWT authentication successful"}'
```

**Expected response:** `201 Created`.

### 3. POST with expired token

Temporarily changed JWT expiration to:

```csharp
var expiresAt = DateTime.UtcNow.AddMinutes(-5);
```

Generated an expired token through the login endpoint.

**Request:**

```powershell
curl.exe -i -X POST "http://localhost:5139/api/quotes" -H "Content-Type: application/json" -H "Authorization: Bearer $expiredToken" -d '{"author":"Test User","text":"Expired token test"}'
```

**Actual response:**

```http
HTTP/1.1 401 Unauthorized
WWW-Authenticate: Bearer error="invalid_token", error_description="The token expired at '12/08/2026 08:39:34'"
Content-Length: 0
```

**Result:** Passed.