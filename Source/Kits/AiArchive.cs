using System.Buffers.Binary;
using System.Security.Cryptography;

namespace AudionSystemManager.Kits;

// AIBAK v1: magic, random 256-bit salt, plaintext length, 1 MiB AES-GCM
// records (ciphertext followed by tag). AAD covers the entire header.
// A fresh key per archive and sequential nonces bind record order and count.
internal static class AiArchive
{
    const int Chunk = 1024 * 1024;
    static ReadOnlySpan<byte> Magic => "AUDION01"u8;

    public static void Protect(string source, string destination, string password)
    {
        if (password.Length < 12 || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Password must contain at least 12 characters / Пароль от 12 символов");
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".partial";
        using var input = File.OpenRead(source);
        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
        {
            try
            {
                Transform(input, output, password, true);
                output.Flush(true);
            }
            catch { output.Dispose(); File.Delete(temp); throw; }
        }
        try
        {
            using var check = File.OpenRead(temp);
            using var sha = SHA256.Create();
            using var verifier = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
            Transform(check, verifier, password, false);
            verifier.FlushFinalBlock();
            input.Position = 0;
            if (!SHA256.HashData(input).SequenceEqual(sha.Hash!)) throw new InvalidDataException("Archive read-back failed");
            check.Close();
            File.Move(temp, destination, false);
        }
        finally { File.Delete(temp); }
    }

    public static void Unlock(string source, string destination, string password)
    {
        using var input = File.OpenRead(source);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        try { Transform(input, output, password, false); }
        catch
        {
            output.Dispose();
            File.Delete(destination);
            throw;
        }
    }

    static void Transform(Stream input, Stream output, string password, bool encrypt)
    {
        var header = new byte[48];
        if (encrypt)
        {
            Magic.CopyTo(header);
            RandomNumberGenerator.Fill(header.AsSpan(8, 32));
            BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(40), input.Length);
            output.Write(header);
        }
        else input.ReadExactly(header);
        long length = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(40));
        if (!header.AsSpan(0, 8).SequenceEqual(Magic) || length < 1 ||
            (!encrypt && input.Length != checked(48 + length + 16 * (1 + (length-1)/Chunk))))
            throw new InvalidDataException("Invalid AI backup / Неверный формат или размер копии");
        var key = Rfc2898DeriveBytes.Pbkdf2(password, header.AsSpan(8, 32), 600000, HashAlgorithmName.SHA256, 32);
        var plain = new byte[Chunk];
        try
        {
            using var aes = new AesGcm(key, 16);
            var cipher = new byte[Chunk];
            var nonce = new byte[12];
            var tag = new byte[16];
            ulong counter = 0;
            while (length > 0)
            {
                int n = (int)Math.Min(length, Chunk);
                BinaryPrimitives.WriteUInt64BigEndian(nonce.AsSpan(4), counter++);
                if (encrypt)
                {
                    input.ReadExactly(plain.AsSpan(0, n));
                    aes.Encrypt(nonce, plain.AsSpan(0, n), cipher.AsSpan(0, n), tag, header);
                    output.Write(cipher, 0, n);
                    output.Write(tag);
                }
                else
                {
                    input.ReadExactly(cipher.AsSpan(0, n));
                    input.ReadExactly(tag);
                    aes.Decrypt(nonce, cipher.AsSpan(0, n), tag, plain.AsSpan(0, n), header);
                    output.Write(plain, 0, n);
                }
                length -= n;
            }
        }
        catch (AuthenticationTagMismatchException)
        {
            throw new InvalidDataException("Incorrect password or damaged backup / Неверный пароль или повреждённая копия");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}
