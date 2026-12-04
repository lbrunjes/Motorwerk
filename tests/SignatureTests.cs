using System.Buffers.Binary;
using System.Formats.Asn1;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Motorwerk;

namespace tests;

public class SignatureTests
{
    static byte[] Game()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("g.csproj"), "<Project><PropertyGroup><AssemblyName>g</AssemblyName></PropertyGroup></Project>");
        File.WriteAllText(dir.File("G.cs"), "public class G : Motorwerk.IGame { public string Name => \"g\"; public void Init(Motorwerk.Engine e) { } }");
        return GameLoader.Compile(dir.File("g.csproj")).Pe;
    }

    static X509Certificate2 CodeSigningCertificate(string name)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.3")], false));
        return request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(30));
    }

    /// <summary>A minimal Authenticode signer (what signtool does), so the checker can be tested end to end.</summary>
    static byte[] Sign(byte[] pe, X509Certificate2 certificate)
    {
        var file = pe.Concat(new byte[(8 - pe.Length % 8) % 8]).ToArray();
        var headers = new PEHeaders(new MemoryStream(file));
        var checksum = headers.PEHeaderStartOffset + 64;
        var pointer = headers.PEHeaderStartOffset + (headers.PEHeader!.Magic == PEMagic.PE32Plus ? 112 : 96) + 32;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(file, 0, checksum);
        hash.AppendData(file, checksum + 4, pointer - checksum - 4);
        hash.AppendData(file, pointer + 8, file.Length - pointer - 8);
        var fileHash = hash.GetHashAndReset();

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.3.6.1.4.1.311.2.1.15");
                writer.WriteNull();
            }
            using (writer.PushSequence())
            {
                using (writer.PushSequence()) writer.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1");
                writer.WriteOctetString(fileHash);
            }
        }
        var indirect = writer.Encode();
        AsnDecoder.ReadEncodedValue(indirect, AsnEncodingRules.DER, out var start, out var length, out _);

        writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0)))
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.840.113549.1.9.3");
                using (writer.PushSetOf()) writer.WriteObjectIdentifier("1.3.6.1.4.1.311.2.1.4");
            }
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier("1.2.840.113549.1.9.4");
                using (writer.PushSetOf()) writer.WriteOctetString(SHA256.HashData(indirect.AsSpan(start, length)));
            }
        }
        var attributes = writer.Encode();
        var toSign = attributes.ToArray();
        toSign[0] = 0x31;
        using var key = certificate.GetRSAPrivateKey()!;
        var signature = key.SignData(toSign, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier("1.2.840.113549.1.7.2");
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(1);
                using (writer.PushSetOf())
                using (writer.PushSequence()) writer.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1");
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.3.6.1.4.1.311.2.1.4");
                    using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0))) writer.WriteEncodedValue(indirect);
                }
                using (writer.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0))) writer.WriteEncodedValue(certificate.RawData);
                using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    using (writer.PushSequence())
                    {
                        writer.WriteEncodedValue(certificate.IssuerName.RawData);
                        writer.WriteIntegerUnsigned(certificate.SerialNumberBytes.Span);
                    }
                    using (writer.PushSequence()) writer.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1");
                    writer.WriteEncodedValue(attributes);
                    using (writer.PushSequence()) writer.WriteObjectIdentifier("1.2.840.113549.1.1.1");
                    writer.WriteOctetString(signature);
                }
            }
        }
        var pkcs7 = writer.Encode();

        var entry = new byte[(8 + pkcs7.Length + 7) / 8 * 8];
        BinaryPrimitives.WriteInt32LittleEndian(entry, 8 + pkcs7.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(4), 0x0200);
        BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(6), 2);
        pkcs7.CopyTo(entry, 8);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(pointer), file.Length);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(pointer + 4), entry.Length);
        return [.. file, .. entry];
    }

    [Test]
    public void UnsignedFilesSayUnsigned() => Assert.That(Authenticode.Verify(Game()).Status, Is.EqualTo(SignatureStatus.Unsigned));

    [Test]
    public void ASignedFileShowsItsSignerButASelfSignedCertificateIsntTrusted()
    {
        using var certificate = CodeSigningCertificate("Ada's Games");
        var result = Authenticode.Verify(Sign(Game(), certificate));
        Assert.That(result.Status, Is.EqualTo(SignatureStatus.Untrusted), result.Detail);
        Assert.That(result.Signer, Is.EqualTo("Ada's Games"));
    }

    [Test]
    public void ChangingASignedFileBreaksTheSignature()
    {
        using var certificate = CodeSigningCertificate("Ada's Games");
        var signed = Sign(Game(), certificate);
        var tampered = signed.ToArray();
        tampered[600] ^= 0xFF; // somewhere in the code, well before the signature
        var result = Authenticode.Verify(tampered);
        Assert.That(result.Status, Is.EqualTo(SignatureStatus.Invalid));
        Assert.That(result.Detail, Does.Contain("changed after it was signed"));

        var forged = signed.ToArray();
        forged[^20] ^= 0xFF; // inside the signature bytes
        Assert.That(Authenticode.Verify(forged).Status, Is.EqualTo(SignatureStatus.Invalid));
    }

    [Test]
    public void DiscoverShowsTheSignature()
    {
        using var dir = new TempDir();
        using var certificate = CodeSigningCertificate("Ada's Games");
        File.WriteAllBytes(dir.File("g.dll"), Sign(Game(), certificate));
        var game = GameCatalog.Discover(dir.Path).Single();
        Assert.That(game.Signature.Status, Is.EqualTo(SignatureStatus.Untrusted));
        Assert.That(game.Signature.Signer, Is.EqualTo("Ada's Games"));
        Assert.That(GameLoader.Load(dir.File("g.dll")).Game.Name, Is.EqualTo("g"), "a signed dll still loads");
    }
}
