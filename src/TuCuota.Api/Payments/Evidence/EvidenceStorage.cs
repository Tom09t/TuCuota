using System.Net;
using System.Security.Cryptography;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.DataProtection;

namespace TuCuota.Api.Payments.Evidence;

/// <summary>Repositorio privado de archivos de evidencia (E10: compatible con S3; MinIO en desarrollo). Sólo guarda contenido cifrado.</summary>
public interface IEvidenceStore
{
    /// <summary>Guarda un objeto nuevo. Nunca sobrescribe: si la clave existe, falla (SPEC-020).</summary>
    Task PutAsync(string key, byte[] content, CancellationToken cancellationToken);
    Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken);
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}

public sealed class EvidenceStorageOptions
{
    public Uri? ServiceUrl { get; set; }
    public string? Bucket { get; set; }
    public string? AccessKey { get; set; }
    public string? SecretKey { get; set; }
    public string Region { get; set; } = "us-east-1";
    /// <summary>VersityGW (desarrollo) usa rutas; los buckets de Railway (entorno de prueba, R6.8) usan subdominio virtual.</summary>
    public bool ForcePathStyle { get; set; } = true;

    public bool IsConfigured => ServiceUrl is not null && !string.IsNullOrWhiteSpace(Bucket)
        && !string.IsNullOrWhiteSpace(AccessKey) && !string.IsNullOrWhiteSpace(SecretKey);
}

public sealed class EvidenceObjectExistsException(string key) : Exception($"Evidence object {key} already exists.");

public sealed class S3EvidenceStore : IEvidenceStore, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly string _bucket;

    public S3EvidenceStore(EvidenceStorageOptions options)
    {
        _bucket = options.Bucket!;
        _client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKey, options.SecretKey), new AmazonS3Config
        {
            ServiceURL = options.ServiceUrl!.ToString(), ForcePathStyle = options.ForcePathStyle, AuthenticationRegion = options.Region,
            UseHttp = options.ServiceUrl.Scheme == Uri.UriSchemeHttp,
        });
    }

    public async Task PutAsync(string key, byte[] content, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content, writable: false);
        try
        {
            await _client.PutObjectAsync(new PutObjectRequest
            {
                BucketName = _bucket, Key = key, InputStream = stream, ContentType = "application/octet-stream", IfNoneMatch = "*",
                AutoCloseStream = false,
            }, cancellationToken);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
        {
            throw new EvidenceObjectExistsException(key);
        }
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _client.GetObjectAsync(_bucket, key, cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken) => _client.DeleteObjectAsync(_bucket, key, cancellationToken);

    public void Dispose() => _client.Dispose();
}

/// <summary>
/// Cifrado de sobre: cada archivo tiene su propia clave AES-256-GCM, protegida con Data Protection. El identificador de la evidencia va
/// como dato asociado, así un objeto copiado bajo otra evidencia no se puede descifrar.
/// </summary>
public sealed class EvidenceCipher(IDataProtectionProvider provider)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly IDataProtector _protector = provider.CreateProtector("TuCuota.Payments.Evidence.v1");

    public (byte[] Sealed, string WrappedKey) Seal(Guid evidenceId, byte[] content)
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var output = new byte[NonceSize + TagSize + content.Length];
        nonce.CopyTo(output, 0);
        using (var aes = new AesGcm(key, TagSize))
            aes.Encrypt(nonce, content, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize), evidenceId.ToByteArray());
        var wrapped = _protector.Protect(Convert.ToBase64String(key));
        CryptographicOperations.ZeroMemory(key);
        return (output, wrapped);
    }

    public byte[] Open(Guid evidenceId, byte[] sealedContent, string wrappedKey)
    {
        var key = Convert.FromBase64String(_protector.Unprotect(wrappedKey));
        try
        {
            var plain = new byte[sealedContent.Length - NonceSize - TagSize];
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(sealedContent.AsSpan(0, NonceSize), sealedContent.AsSpan(NonceSize + TagSize), sealedContent.AsSpan(NonceSize, TagSize), plain,
                evidenceId.ToByteArray());
            return plain;
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }
}
