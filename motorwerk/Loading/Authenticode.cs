using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Formats.Asn1;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Motorwerk;

public enum SignatureStatus
{
    /// <summary>No signature.</summary>
    Unsigned,
    /// <summary>A signature that doesn't match the file (it was changed after signing) or can't be read.</summary>
    Invalid,
    /// <summary>The file is intact and signed, but the certificate isn't trusted by this computer (e.g. self-signed).</summary>
    Untrusted,
    /// <summary>Intact, signed, and the certificate chains to a root this computer trusts for code signing.</summary>
    Trusted,
}

/// <summary>Who signed a file and whether that holds up. <see cref="Detail"/> explains anything short of Trusted.</summary>
public sealed record SignatureInfo(SignatureStatus Status, string Signer = "", string Detail = "");

/// <summary>
/// Checks Authenticode signatures (what Windows signtool adds) on .dll files, on any OS, using only
/// .NET's built-in crypto. It checks three things: the file's hash matches the signed hash, the signature
/// over that hash is valid for the signing certificate, and the certificate chains to a trusted root with
/// code-signing use. Revocation isn't checked (that needs the network). On Linux the trust store is the
/// system's, which may not include every Windows code-signing root.
/// </summary>
public static class Authenticode
{
    const string SignedDataOid = "1.2.840.113549.1.7.2", IndirectDataOid = "1.3.6.1.4.1.311.2.1.4";
    const string MessageDigestOid = "1.2.840.113549.1.9.4", CodeSigningOid = "1.3.6.1.5.5.7.3.3";
    static readonly string[] TimestampOids = ["1.2.840.113549.1.9.6", "1.3.6.1.4.1.311.3.3.1"];
    static readonly Asn1Tag Context0 = new(TagClass.ContextSpecific, 0, true), Context1 = new(TagClass.ContextSpecific, 1, true);

    public static SignatureInfo Verify(string path) => Verify(File.ReadAllBytes(path));

    public static SignatureInfo Verify(byte[] file)
    {
        try
        {
            using var pe = new PEReader(ImmutableArray.Create(file));
            var headers = pe.PEHeaders;
            var table = headers.PEHeader!.CertificateTableDirectory; // a file offset, not an RVA
            if (table.Size == 0) return new(SignatureStatus.Unsigned);
            var (start, size) = (table.RelativeVirtualAddress, table.Size);
            if (start < 0 || size < 8 || start + size > file.Length) return new(SignatureStatus.Invalid, Detail: "the signature lies outside the file");
            var length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(start));
            if (BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(start + 6)) != 2 || length < 8 || length > size)
                return new(SignatureStatus.Invalid, Detail: "not a PKCS#7 signature");

            // The signed hash covers the whole file except the checksum, the pointer to the signature, and the signature itself.
            var optional = headers.PEHeaderStartOffset;
            var checksum = optional + 64;
            var pointer = optional + (headers.PEHeader.Magic == PEMagic.PE32Plus ? 112 : 96) + 4 * 8;
            return Check(file.AsMemory(start + 8, length - 8), algorithm =>
            {
                using var hash = IncrementalHash.CreateHash(algorithm);
                hash.AppendData(file, 0, checksum);
                hash.AppendData(file, checksum + 4, pointer - checksum - 4);
                hash.AppendData(file, pointer + 8, start - pointer - 8);
                hash.AppendData(file, start + size, file.Length - start - size);
                return hash.GetHashAndReset();
            });
        }
        catch (Exception e) when (e is AsnContentException or CryptographicException or BadImageFormatException or ArgumentException or InvalidOperationException)
        {
            return new(SignatureStatus.Invalid, Detail: e.Message);
        }
    }

    static SignatureInfo Check(ReadOnlyMemory<byte> pkcs7, Func<HashAlgorithmName, byte[]> fileHash)
    {
        // ContentInfo { signedData OID, [0] SignedData }
        var content = new AsnReader(pkcs7, AsnEncodingRules.BER).ReadSequence();
        if (content.ReadObjectIdentifier() != SignedDataOid) return new(SignatureStatus.Invalid, Detail: "not signed data");
        var signedData = content.ReadSequence(Context0).ReadSequence();
        signedData.ReadInteger();
        signedData.ReadSetOf();
        var encapsulated = signedData.ReadSequence();
        if (encapsulated.ReadObjectIdentifier() != IndirectDataOid) return new(SignatureStatus.Invalid, Detail: "not an Authenticode signature");
        var indirect = encapsulated.ReadSequence(Context0).ReadEncodedValue();

        // SpcIndirectDataContent { data, DigestInfo { algorithm, digest } }: the digest is the file hash.
        var indirectReader = new AsnReader(indirect, AsnEncodingRules.BER).ReadSequence();
        indirectReader.ReadEncodedValue();
        var digestInfo = indirectReader.ReadSequence();
        var fileAlgorithm = HashName(digestInfo.ReadSequence().ReadObjectIdentifier());
        if (!digestInfo.ReadOctetString().AsSpan().SequenceEqual(fileHash(fileAlgorithm)))
            return new(SignatureStatus.Invalid, Detail: "the file was changed after it was signed");

        var certificates = new X509Certificate2Collection();
        if (signedData.HasData && signedData.PeekTag().HasSameClassAndValue(Context0))
        {
            var set = signedData.ReadSetOf(Context0);
            while (set.HasData)
            {
                var encoded = set.ReadEncodedValue();
                if (encoded.Span[0] == 0x30) certificates.Add(X509CertificateLoader.LoadCertificate(encoded.Span));
            }
        }
        if (signedData.HasData && signedData.PeekTag().HasSameClassAndValue(Context1)) signedData.ReadEncodedValue(); // CRLs

        // SignerInfo { version, issuer + serial, digest algorithm, [0] signed attributes, signature algorithm, signature, [1] unsigned }
        var signer = signedData.ReadSetOf().ReadSequence();
        signer.ReadInteger();
        var id = signer.ReadSequence();
        var issuer = id.ReadEncodedValue();
        var serial = id.ReadIntegerBytes().ToArray().SkipWhile(b => b == 0).ToArray();
        var signerAlgorithm = HashName(signer.ReadSequence().ReadObjectIdentifier());
        if (!signer.HasData || !signer.PeekTag().HasSameClassAndValue(Context0)) return new(SignatureStatus.Invalid, Detail: "no signed attributes");
        var attributes = signer.ReadEncodedValue();
        signer.ReadSequence();
        var signature = signer.ReadOctetString();
        var timestamped = false;
        if (signer.HasData && signer.PeekTag().HasSameClassAndValue(Context1))
        {
            var unsigned = signer.ReadSetOf(Context1);
            while (unsigned.HasData) timestamped |= TimestampOids.Contains(unsigned.ReadSequence().ReadObjectIdentifier());
        }

        // The signed attributes must carry the hash of the SpcIndirectDataContent's contents (without its tag and length).
        AsnDecoder.ReadEncodedValue(indirect.Span, AsnEncodingRules.BER, out var contentStart, out var contentLength, out _);
        var expected = CryptographicOperations.HashData(signerAlgorithm, indirect.Span.Slice(contentStart, contentLength));
        var attributeSet = new AsnReader(attributes, AsnEncodingRules.BER).ReadSetOf(Context0);
        var digestFound = false;
        while (attributeSet.HasData)
        {
            var attribute = attributeSet.ReadSequence();
            if (attribute.ReadObjectIdentifier() == MessageDigestOid)
                digestFound = attribute.ReadSetOf().ReadOctetString().AsSpan().SequenceEqual(expected);
        }
        if (!digestFound) return new(SignatureStatus.Invalid, Detail: "the signature doesn't cover this file's hash");

        var certificate = certificates.FirstOrDefault(c =>
            c.IssuerName.RawData.AsSpan().SequenceEqual(issuer.Span) && c.SerialNumberBytes.ToArray().SkipWhile(b => b == 0).SequenceEqual(serial));
        if (certificate is null) return new(SignatureStatus.Invalid, Detail: "the signing certificate is missing");
        var name = certificate.GetNameInfo(X509NameType.SimpleName, false);

        // The signature is over the signed attributes encoded as a plain SET (tag 0x31 instead of [0]).
        var signed = attributes.ToArray();
        signed[0] = 0x31;
        using var rsa = certificate.GetRSAPublicKey();
        using var ecdsa = rsa is null ? certificate.GetECDsaPublicKey() : null;
        var valid = rsa?.VerifyData(signed, signature, signerAlgorithm, RSASignaturePadding.Pkcs1)
            ?? ecdsa?.VerifyData(signed, signature, signerAlgorithm, DSASignatureFormat.Rfc3279DerSequence)
            ?? false;
        if (!valid) return new(SignatureStatus.Invalid, name, "the signature doesn't match the certificate");

        X509ChainStatus[] Build(DateTime at)
        {
            using var chain = new X509Chain();
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.ExtraStore.AddRange(certificates);
            chain.ChainPolicy.ApplicationPolicy.Add(new Oid(CodeSigningOid));
            chain.ChainPolicy.VerificationTime = at;
            return chain.Build(certificate) ? [] : chain.ChainStatus;
        }

        // A timestamped signature stays good after its certificate expires, so check it as of then.
        // (The timestamp itself isn't verified.)
        var expired = DateTime.Now > certificate.NotAfter;
        var problems = Build(timestamped && expired ? certificate.NotAfter.AddMinutes(-1) : DateTime.Now);
        var note = timestamped && expired ? "timestamped; the certificate has since expired" : "";
        if (problems.Length == 0) return new(SignatureStatus.Trusted, name, note);
        var why = string.Join("; ", problems.Select(p => p.StatusInformation.Trim()).Where(i => i.Length > 0).Distinct());
        return new(SignatureStatus.Untrusted, name, why.Length > 0 ? why : "not trusted");
    }

    static HashAlgorithmName HashName(string oid) => oid switch
    {
        "1.3.14.3.2.26" => HashAlgorithmName.SHA1,
        "2.16.840.1.101.3.4.2.1" => HashAlgorithmName.SHA256,
        "2.16.840.1.101.3.4.2.2" => HashAlgorithmName.SHA384,
        "2.16.840.1.101.3.4.2.3" => HashAlgorithmName.SHA512,
        _ => throw new CryptographicException($"unsupported hash algorithm {oid}"),
    };
}
