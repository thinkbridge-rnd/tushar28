# Day 3 — Authorization Integration Tests

[![CI](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/thinkbridge-rnd/tushar28/actions/workflows/ci.yml)

## Overview

Integration tests verify authentication, authorization policies, quote ownership, expired access tokens, and revoked refresh tokens.

## Test Coverage

1. Anonymous request returns `401 Unauthorized`.
2. Authenticated user without quote ownership returns `403 Forbidden`.
3. Quote owner successfully deletes their quote (`204 No Content`).
4. Expired access token returns `401 Unauthorized`.
5. Revoked refresh token returns `401 Unauthorized`.

## Integration Tests

### 1. User is not the quote owner — 403

```csharp
[Fact]
public async Task DeleteQuote_WhenUserIsNotOwner_Returns403Forbidden()
{
    using var factory = new CustomWebApplicationFactory();
    using var client = factory.CreateClient();

    var response = await client.DeleteAsync("/api/quotes/100");

    Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
}
```

### 2. Anonymous user — 401

```csharp
[Fact]
public async Task DeleteQuote_WhenUserIsAnonymous_Returns401Unauthorized()
{
    using var factory = new CustomWebApplicationFactory(authenticate: false);
    using var client = factory.CreateClient();

    var response = await client.DeleteAsync("/api/quotes/100");

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
}
```

### 3. Quote owner — 204

```csharp
[Fact]
public async Task DeleteQuote_WhenUserIsOwner_Returns204NoContent()
{
    using var factory = new CustomWebApplicationFactory(
        quoteOwnerId: "test-user-id");

    using var client = factory.CreateClient();

    var response = await client.DeleteAsync("/api/quotes/100");

    Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
}
```

### 4. Expired access token — 401

```csharp
[Fact]
public async Task DeleteQuote_WhenTokenIsExpired_Returns401Unauthorized()
{
    using var factory = new CustomWebApplicationFactory(
        authenticate: false);

    using var client = factory.CreateClient();

    var configuration = factory.Services
        .GetRequiredService<IConfiguration>();

    var secretKey = configuration["Jwt:SecretKey"]!;
    var issuer = configuration["Jwt:Issuer"]!;
    var audience = configuration["Jwt:Audience"]!;

    var key = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(secretKey));

    var credentials = new SigningCredentials(
        key, SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: issuer,
        audience: audience,
        expires: DateTime.UtcNow.AddMinutes(-5),
        signingCredentials: credentials);

    var tokenString = new JwtSecurityTokenHandler()
        .WriteToken(token);

    client.DefaultRequestHeaders.Authorization =
        new AuthenticationHeaderValue("Bearer", tokenString);

    var response = await client.DeleteAsync("/api/quotes/100");

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
}
```

### 5. Revoked refresh token — 401

```csharp
[Fact]
public async Task Refresh_WhenTokenIsRevoked_Returns401Unauthorized()
{
    using var factory = new CustomWebApplicationFactory(
        authenticate: false);

    using var client = factory.CreateClient();

    var rawRefreshToken = $"test-revoked-{Guid.NewGuid()}";

    var db = factory.Services
        .GetRequiredService<AppDbContext>();

    var user = new User
    {
        Email = $"test-{Guid.NewGuid()}@example.com",
        PasswordHash = "test-hash"
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    db.RefreshTokens.Add(new RefreshToken
    {
        Token = RefreshTokenService.HashToken(rawRefreshToken),
        UserId = user.Id,
        FamilyId = Guid.NewGuid(),
        ExpiresAt = DateTime.UtcNow.AddDays(7),
        RevokedAt = DateTime.UtcNow
    });

    await db.SaveChangesAsync();

    var response = await client.PostAsJsonAsync(
        "/api/auth/refresh",
        new { refresh_token = rawRefreshToken });

    Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
}
```

## Test Results

Command:

```powershell
dotnet test Tests.Authorization/Tests.Authorization.csproj --configuration Release
```

Output:

```text
Test summary:
Total: 5
Failed: 0
Succeeded: 5
Skipped: 0
Duration: 12.0s

Build succeeded in 15.8s
```

**Status:** All 5 authorization integration tests passed.

## GitHub Actions

Workflow: `.github/workflows/ci.yml`

The repo-wide CI workflow restores, builds, and runs these authorization integration tests together with every other day-1, day-2 and day-3 test project.