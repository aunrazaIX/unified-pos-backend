using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace UnifiedPOS.Application.Common
{
    public static class OperationHash
    {
        private const int CredentialIterations = 100_000;
        private const int CredentialOutputBytes = 64;

        // Idempotency must not become a fast password-guessing oracle in a database dump.
        public static string Credential(string secret, string key, Guid actorId)
        {
            if (!Guid.TryParse(key, out var operationId) || operationId == Guid.Empty) throw PosException.Invalid("Idempotency-Key must be a non-empty UUID.");
            var salt = SHA256.HashData(Encoding.UTF8.GetBytes($"{actorId:N}:{operationId:N}"));
            return Convert.ToHexString(Rfc2898DeriveBytes.Pbkdf2(secret, salt, CredentialIterations, HashAlgorithmName.SHA512, CredentialOutputBytes));
        }

        public static string Of<T>(T value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    }
}
