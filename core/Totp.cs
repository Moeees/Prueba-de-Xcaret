using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace Valet;

public static class Totp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    internal static string NewSecret()
    {
        var key = RandomNumberGenerator.GetBytes(20);
        var text = new char[32];
        for (int byteIndex = 0, charIndex = 0; byteIndex < key.Length; byteIndex += 5)
        {
            var block = BinaryPrimitives.ReadUInt32BigEndian(key.AsSpan(byteIndex, 4));
            var bits = ((ulong)block << 8) | key[byteIndex + 4];
            for (var shift = 35; shift >= 0; shift -= 5)
                text[charIndex++] = Alphabet[(int)((bits >> shift) & 31)];
        }
        return new string(text);
    }

    public static string CodeAt(string secret, long step)
    {
        if (secret.Length != 32)
            throw new ArgumentException("Clave de autenticador inválida.", nameof(secret));
        Span<byte> key = stackalloc byte[20];
        for (int charIndex = 0, byteIndex = 0; charIndex < secret.Length;)
        {
            ulong bits = 0;
            for (var i = 0; i < 8; i++)
            {
                int value = Alphabet.IndexOf(secret[charIndex++]);
                if (value < 0)
                    throw new ArgumentException("Clave de autenticador inválida.", nameof(secret));
                bits = (bits << 5) | (uint)value;
            }
            for (var shift = 32; shift >= 0; shift -= 8)
                key[byteIndex++] = (byte)(bits >> shift);
        }

        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var digest = HMACSHA1.HashData(key, counter);
        CryptographicOperations.ZeroMemory(key);
        int offset = digest[^1] & 15;
        uint code = (BinaryPrimitives.ReadUInt32BigEndian(digest.AsSpan(offset, 4)) & 0x7fffffff) % 1000000;
        return code.ToString("D6", CultureInfo.InvariantCulture);
    }

    internal static long? Verify(string secret, string code, DateTimeOffset now, long lastUsed)
    {
        if (code.Length != 6 || !code.All(char.IsAsciiDigit))
            return null;
        long step = now.ToUnixTimeSeconds() / 30;
        foreach (long candidate in new[] { step, step - 1, step + 1 })
        {
            if (candidate > lastUsed && CodeAt(secret, candidate) == code)
                return candidate;
        }
        return null;
    }
}
