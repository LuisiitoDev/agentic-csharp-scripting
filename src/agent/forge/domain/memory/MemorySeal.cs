// The sealed form of the agents' memory: AES-256-GCM, so the stored copy can be neither read nor changed without the key.
// Layout: one version byte (1), a 12-byte random nonce, the 16-byte tag, then the ciphertext. The associated data names
// the target, so a sealed memory of one target does not open as the memory of another. Pure: bytes in, bytes out.

using System.Security.Cryptography;
using System.Text;

static class MemorySeal
{
    const byte Version = 1;
    const int NonceSize = 12;
    const int TagSize = 16;
    public const int KeySize = 32;

    public static byte[] Seal(byte[] plain, byte[] key, string target)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var sealedBytes = new byte[1 + NonceSize + TagSize + plain.Length];
        sealedBytes[0] = Version;
        nonce.CopyTo(sealedBytes, 1);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, sealedBytes.AsSpan(1 + NonceSize + TagSize), sealedBytes.AsSpan(1 + NonceSize, TagSize),
            AssociatedData(target));
        return sealedBytes;
    }

    // The plain memory, or null when the bytes are not a memory sealed with this key for this target.
    public static byte[]? Open(byte[] sealedBytes, byte[] key, string target)
    {
        if (sealedBytes.Length < 1 + NonceSize + TagSize || sealedBytes[0] != Version) return null;
        var plain = new byte[sealedBytes.Length - 1 - NonceSize - TagSize];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(sealedBytes.AsSpan(1, NonceSize), sealedBytes.AsSpan(1 + NonceSize + TagSize),
                sealedBytes.AsSpan(1 + NonceSize, TagSize), plain, AssociatedData(target));
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        return plain;
    }

    static byte[] AssociatedData(string target) => Encoding.UTF8.GetBytes("forge-memory/v1\n" + target.ToLowerInvariant());
}
