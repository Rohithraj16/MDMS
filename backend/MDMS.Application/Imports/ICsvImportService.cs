namespace MDMS.Application.Imports;

public interface ICsvImportService
{
    Task<CustomerImportPreviewDto> PreviewCustomersAsync(
        string fileName,
        long fileSizeBytes,
        Stream csvStream,
        CancellationToken cancellationToken = default);

    Task<CsvImportCommitResultDto> ConfirmCustomersAsync(
        CustomerImportConfirmRequest request,
        CancellationToken cancellationToken = default);

    Task<MeterImportPreviewDto> PreviewMetersAsync(
        string fileName,
        long fileSizeBytes,
        Stream csvStream,
        CancellationToken cancellationToken = default);

    Task<CsvImportCommitResultDto> ConfirmMetersAsync(
        MeterImportConfirmRequest request,
        CancellationToken cancellationToken = default);
}
