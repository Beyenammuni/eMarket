
namespace eMarket.Application.Common.Interfaces;

public interface IFileStorageService
{
    Task<string> UploadAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        string folder,
        CancellationToken cancellationToken = default);

    string GetReadUrl(
        string objectKey,
        TimeSpan? expiration = null);

    Task DeleteAsync(
        string objectKey,
        CancellationToken cancellationToken = default);
}
