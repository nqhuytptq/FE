#pragma warning disable CA1416
using System.DirectoryServices.AccountManagement;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;
using DebtManagement.Shared.DTOs;
using DebtManagement.Application.Interfaces;
using DebtManagement.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace DebtManagement.Application.Services;

public class AuthService(IUserRepository userRepo, IConfiguration config) : IAuthService
{
    public async Task<LoginResponse?> LoginAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return null;

        var rawInput = email.Trim().ToLowerInvariant();
        var adAccount = rawInput.Contains('@') ? rawInput.Split('@')[0] : rawInput;
        var adDomain = config["ActiveDirectory:Domain"]?.Trim().ToLowerInvariant() ?? string.Empty;
        var emailDomain = config["ActiveDirectory:EmailDomain"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(emailDomain))
            emailDomain = adDomain;

        // Tra cứu tài khoản trong bảng AppUsers (hỗ trợ nhập username ngắn gọn, @vietcombank.com.vn hoặc @ho.vcb.com)
        var primaryEmail = !string.IsNullOrEmpty(emailDomain)
            ? $"{adAccount}@{emailDomain}"
            : rawInput;

        var user = await userRepo.GetByEmailAsync(rawInput.Contains('@') ? rawInput : primaryEmail);
        if (user == null && primaryEmail != rawInput)
            user = await userRepo.GetByEmailAsync(primaryEmail);
        if (user == null && adAccount != rawInput)
            user = await userRepo.GetByEmailAsync(adAccount);

        if (user == null || !user.IsActive)
            return null;

       var adEnabled = string.Equals(config["ActiveDirectory:Enabled"], "true", StringComparison.OrdinalIgnoreCase);
        var allowLocalFallback = !string.Equals(config["ActiveDirectory:AllowLocalFallback"], "false", StringComparison.OrdinalIgnoreCase);
        var isAuthenticated = false;

        if (adEnabled)
        {
            if (TryValidateActiveDirectory(adAccount, password, out var adDisplayName))
            {
                isAuthenticated = true;

                // Tự động đồng bộ Họ tên từ DisplayName trên ADUC nếu có thay đổi
                if (!string.IsNullOrWhiteSpace(adDisplayName) && !string.Equals(user.Name, adDisplayName, StringComparison.Ordinal))
                {
                    user.Name = adDisplayName.Trim();
                    await userRepo.UpdateAsync(user);
                }
            }
        }

        // Dự phòng cho tài khoản nội bộ lưu mật khẩu BCrypt trong DB (ví dụ: adminadTAH)
        if (!isAuthenticated && allowLocalFallback
            && !string.IsNullOrWhiteSpace(user.PasswordHash)
            && user.PasswordHash.StartsWith("$2", StringComparison.Ordinal))
        {
            isAuthenticated = BCrypt.Net.BCrypt.Verify(password, user.PasswordHash);
        }

        if (!isAuthenticated)
            return null;

        var token = GenerateJwt(user);
        return new LoginResponse(token, MapUser(user));
    }

    private bool TryValidateActiveDirectory(string samAccountName, string password, out string? displayName)
    {
        displayName = null;
        try
        {
            var domain = config["ActiveDirectory:Domain"]?.Trim();
            var ldapServer = config["ActiveDirectory:LdapServer"]?.Trim();
            var container = config["ActiveDirectory:Container"]?.Trim();

            var target = !string.IsNullOrWhiteSpace(ldapServer) ? ldapServer : domain;
            if (string.IsNullOrWhiteSpace(target))
                return false;

            using var context = string.IsNullOrWhiteSpace(container)
                ? new PrincipalContext(ContextType.Domain, target)
                : new PrincipalContext(ContextType.Domain, target, container);

            if (!context.ValidateCredentials(samAccountName, password, ContextOptions.Negotiate))
                return false;

            using var adUser = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
            displayName = adUser?.DisplayName;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private string GenerateJwt(AppUser user)
    {
        var jwtKey = config["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key missing");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("name", user.Name),
        };

        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"],
            audience: config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.AddHours(12),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static AppUserDto MapUser(AppUser u) => new(
        u.Id, u.Name, u.Email, u.Role,
        u.DepartmentId, u.Department?.Name, u.Department?.Code,
        u.IsActive, u.CreatedAt);
}