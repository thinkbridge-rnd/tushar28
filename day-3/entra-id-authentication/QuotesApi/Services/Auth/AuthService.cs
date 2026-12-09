
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using QuotesApi.Data;
using QuotesApi.DTOs.Auth;
using QuotesApi.Models;

namespace QuotesApi.Services.Auth;

public class AuthService : IAuthService
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _configuration;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly RefreshTokenRotationService _rotationService;
    private readonly IClock _clock;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        AppDbContext context,
        IConfiguration configuration,
        IRefreshTokenService refreshTokenService,
        RefreshTokenRotationService rotationService,
        IClock clock,
        ILogger<AuthService> logger)
    {
        _context = context;
        _configuration = configuration;
        _refreshTokenService = refreshTokenService;
        _rotationService = rotationService;
        _clock = clock;
        _logger = logger;
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _context.Users
            .FirstOrDefaultAsync(x => x.Email == email);

        if (user is null ||
            !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return null;
        }

        var now = _clock.UtcNow;

        var accessToken = GenerateAccessToken(user, now);

        var rawRefreshToken = _refreshTokenService.GenerateToken();

        var refreshToken = new RefreshToken
        {
            Token = _refreshTokenService.HashToken(rawRefreshToken),
            UserId = user.Id,
            FamilyId = Guid.NewGuid(),
            ExpiresAt = now.Add(RefreshTokenRotationService.TokenLifetime)
        };

        _context.RefreshTokens.Add(refreshToken);

        await _context.SaveChangesAsync();

        return new LoginResponse(accessToken, rawRefreshToken, 900);
    }

    public async Task<LoginResponse?> RefreshAsync(
        RefreshRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return null;
        }

        var now = _clock.UtcNow;

        var tokenHash = _refreshTokenService
            .HashToken(request.RefreshToken);

        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        var existingToken = await _context.RefreshTokens
            .FirstOrDefaultAsync(x => x.Token == tokenHash);

        // Token does not exist.
        if (existingToken is null)
        {
            return null;
        }

        var state = _rotationService.Evaluate(existingToken);

        // Detect reuse of an already replaced token.
        if (state == RefreshTokenState.Reused)
        {
            var familyTokens = await _context.RefreshTokens
                .Where(x => x.FamilyId == existingToken.FamilyId)
                .ToListAsync();

            _rotationService.RevokeFamily(familyTokens);

            _logger.LogWarning(
                "SECURITY EVENT: Refresh token reuse detected. " +
                "UserId: {UserId}, FamilyId: {FamilyId}",
                existingToken.UserId,
                existingToken.FamilyId);

            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return null;
        }

        // Reject expired or revoked tokens.
        if (state != RefreshTokenState.Active)
        {
            return null;
        }

        var user = await _context.Users
            .FirstOrDefaultAsync(x => x.Id == existingToken.UserId);

        if (user is null)
        {
            return null;
        }

        // Generate replacement refresh token.
        var newRawRefreshToken = _refreshTokenService.GenerateToken();

        var newTokenHash = _refreshTokenService
            .HashToken(newRawRefreshToken);

        // Revoke old token and link it to its replacement.
        var replacement = _rotationService.Rotate(
            existingToken,
            newTokenHash);

        _context.RefreshTokens.Add(replacement);

        // Generate new access token.
        var accessToken = GenerateAccessToken(user, now);

        await _context.SaveChangesAsync();

        await transaction.CommitAsync();

        return new LoginResponse(
            accessToken,
            newRawRefreshToken,
            900);
    }

    private string GenerateAccessToken(User user, DateTime now)
    {
        var secretKey = _configuration["Jwt:SecretKey"]
            ?? throw new InvalidOperationException(
                "JWT secret key is missing.");

        var keyBytes = Convert.FromBase64String(secretKey);

        if (keyBytes.Length < 32)
        {
            throw new InvalidOperationException(
                "JWT signing key must contain at least 256 bits.");
        }

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var signingKey = new SymmetricSecurityKey(keyBytes);

        var credentials = new SigningCredentials(
            signingKey,
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"],
            audience: _configuration["Jwt:Audience"],
            claims: claims,
            notBefore: now,
            expires: now.AddMinutes(15),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
