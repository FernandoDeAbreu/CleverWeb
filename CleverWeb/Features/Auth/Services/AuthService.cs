using CleverWeb.Data;
using CleverWeb.Models;
using Microsoft.AspNetCore.Cryptography.KeyDerivation;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace CleverWeb.Features.Auth.Services
{
    public class AuthService
    {
        public const string SessionVersionClaim = "credential_version";
        private readonly CleverDbContext _db;

        public AuthService(CleverDbContext db)
        {
            _db = db;
        }

        public Usuario? Autenticar(string username, string senha, int? tenantId = null)
        {
            if (SenhaAdministrativaPublicada(senha))
                return null;

            var user = _db.Usuario
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefault(u => u.UserName == username && u.Ativo && u.Tenant.Ativo
                    && (!tenantId.HasValue || u.TenantId == tenantId));

            if (user == null || !VerificarSenha(senha, user.PasswordHash))
                return null;

            user.Membro = _db.Membro.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefault(m => m.Id == user.MembroId && m.TenantId == user.TenantId);
            return user;
        }

        public Task<bool> SessaoValida(ClaimsPrincipal? principal)
        {
            if (!int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                || !int.TryParse(principal?.FindFirstValue("tenant_id"), out var tenantId)
                || principal?.FindFirstValue(SessionVersionClaim) is not { } versao)
                return Task.FromResult(false);

            return VerificarSessao(id, tenantId, principal.HasClaim("is_global_admin", "true"), versao);
        }

        private async Task<bool> VerificarSessao(int id, int tenantId, bool admin, string versao)
        {
            var hash = await _db.Usuario.IgnoreQueryFilters()
                .Where(u => u.Id == id && u.TenantId == tenantId && u.Ativo && u.Tenant.Ativo && u.IsGlobalAdmin == admin)
                .Select(u => u.PasswordHash)
                .SingleOrDefaultAsync();

            return hash != null && VersaoSessao(hash) == versao;
        }

        public static string VersaoSessao(string hash) => Digest(hash);

        // Impressões das duas senhas administrativas removidas do provisionamento antigo.
        internal static bool SenhaAdministrativaPublicada(string senha) => Digest(senha) is
            "240BE518FABD2724DDB6F04EEB1DA5967448D7E831C08C8FA822809F74C720A9"
            or "0A19533D8EAE0719D0E75B3CFB2D80808111B7612756418145CC7103E621F352";

        private static string Digest(string valor) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(valor)));

        public List<CleverWeb.Models.Tenant> ObterTenantsAtivos()
        {
            return _db.Tenant.Where(x => x.Ativo).OrderBy(x => x.Nome).ToList();
        }

        public string ObterSlugTenant(int tenantId)
        {
            var tenant = _db.Tenant.FirstOrDefault(x => x.Id == tenantId && x.Ativo);
            return tenant?.Slug ?? "default";
        }

        public static string HashSenha(string senha)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(128 / 8);

            var hash = Convert.ToBase64String(KeyDerivation.Pbkdf2(
                password: senha,
                salt: salt,
                prf: KeyDerivationPrf.HMACSHA256,
                iterationCount: 100_000,
                numBytesRequested: 256 / 8));

            return $"{Convert.ToBase64String(salt)}:{hash}";
        }

        public static bool VerificarSenha(string senha, string hashArmazenado)
        {
            if (string.IsNullOrWhiteSpace(hashArmazenado))
                return false;

            var separator = hashArmazenado.Contains(':') ? ':' : (hashArmazenado.Contains('.') ? '.' : (char?)null);
            if (separator is null)
                return false;

            var parts = hashArmazenado.Split(separator.Value);
            if (parts.Length != 2)
                return false;

            Span<byte> salt = stackalloc byte[16];
            Span<byte> hashOriginal = stackalloc byte[32];
            if (!Convert.TryFromBase64String(parts[0], salt, out var saltLength) || saltLength != salt.Length
                || !Convert.TryFromBase64String(parts[1], hashOriginal, out var hashLength) || hashLength != hashOriginal.Length)
                return false;

            var hashTentativa = KeyDerivation.Pbkdf2(
                password: senha,
                salt: salt.ToArray(),
                prf: KeyDerivationPrf.HMACSHA256,
                iterationCount: 100_000,
                numBytesRequested: 256 / 8);

            return CryptographicOperations.FixedTimeEquals(hashOriginal, hashTentativa);
        }
    }
}
