using System.Security.Cryptography;
using System.Text.Json;

await AccountResponseTests.RunAsync();

// Local fixture only. The data layout is test-defined, not a captured wire format.
using var client = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
using var server = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
using var other = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
using var sender = CreateCipher(server, client);
using var receiver = CreateCipher(client, server);
using var wrongSession = CreateCipher(other, server);

var expected = new Payload(42, "本地会话测试");
byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(expected);
byte[] nonce = RandomNumberGenerator.GetBytes(12);
byte[] ciphertext = new byte[plaintext.Length];
byte[] tag = new byte[16];
sender.Encrypt(nonce, plaintext, ciphertext, tag);

var options = JsonSerializerOptions.Web;
var fields = new TestData(nonce, ciphertext, tag);
string encoded = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(fields, options));
var response = new FixtureEnvelope(0, encoded, "success");
string wire = JsonSerializer.Serialize(response, options);
var result = JsonSerializer.Deserialize<FixtureEnvelope>(wire, options)
    ?? throw new InvalidDataException("Missing response");
var data = JsonSerializer.Deserialize<TestData>(Convert.FromBase64String(result.Data), options)
    ?? throw new InvalidDataException("Missing data");
if (result.Code != 0 || result.Message != "success" || Read(receiver, data) != expected)
    throw new InvalidDataException("Response mismatch");
Console.WriteLine("PASS ECDH P-256 / SHA-256 / AES-GCM JSON round trip");

ExpectRejected(wrongSession, data, "different session");
data.Ciphertext[0] ^= 1;
ExpectRejected(receiver, data, "modified ciphertext");

static AesGcm CreateCipher(ECDiffieHellman local, ECDiffieHellman peer)
{
    using var publicKey = peer.PublicKey;
    byte[] key = local.DeriveKeyFromHash(publicKey, HashAlgorithmName.SHA256);
    try { return new AesGcm(key, 16); }
    finally { CryptographicOperations.ZeroMemory(key); }
}

static Payload Read(AesGcm cipher, TestData data)
{
    byte[] clear = new byte[data.Ciphertext.Length];
    cipher.Decrypt(data.Nonce, data.Ciphertext, data.Tag, clear);
    return JsonSerializer.Deserialize<Payload>(clear)
        ?? throw new InvalidDataException("Missing payload");
}

static void ExpectRejected(AesGcm cipher, TestData data, string name)
{
    try { Read(cipher, data); }
    catch (AuthenticationTagMismatchException)
    {
        Console.WriteLine($"PASS rejected {name}");
        return;
    }
    throw new InvalidOperationException($"Unexpectedly accepted {name}");
}

record FixtureEnvelope(int Code, string Data, string Message);
record TestData(byte[] Nonce, byte[] Ciphertext, byte[] Tag);
record Payload(int Id, string Name);
