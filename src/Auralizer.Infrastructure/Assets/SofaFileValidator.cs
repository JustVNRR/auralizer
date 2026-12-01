using System.Text;
using Auralizer.Application.Ports;

namespace Auralizer.Infrastructure.Assets;

public sealed class SofaFileValidator : ISofaValidator
{
    private static readonly byte[] Hdf5Magic = [0x89, 0x48, 0x44, 0x46, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] NetCdfClassicMagic1 = [0x43, 0x44, 0x46, 0x01];
    private static readonly byte[] NetCdfClassicMagic2 = [0x43, 0x44, 0x46, 0x02];

    public SofaValidationResult Validate(string sofaFilePath)
    {
        if (string.IsNullOrWhiteSpace(sofaFilePath))
        {
            return new SofaValidationResult(false, "Chemin de fichier SOFA vide.", 0, null);
        }

        if (!File.Exists(sofaFilePath))
        {
            return new SofaValidationResult(false, $"Fichier SOFA introuvable : '{sofaFilePath}'.", 0, null);
        }

        if (!string.Equals(Path.GetExtension(sofaFilePath), ".sofa", StringComparison.OrdinalIgnoreCase))
        {
            return new SofaValidationResult(false, "Extension attendue : .sofa.", 0, null);
        }

        FileInfo fileInfo = new(sofaFilePath);
        if (fileInfo.Length < 64)
        {
            return new SofaValidationResult(false, "Fichier SOFA trop petit ou vide.", fileInfo.Length, null);
        }

        using FileStream stream = File.OpenRead(sofaFilePath);
        byte[] header = new byte[Math.Min(8, (int)fileInfo.Length)];
        int read = stream.Read(header, 0, header.Length);
        if (read < 4)
        {
            return new SofaValidationResult(false, "En-tête SOFA illisible.", fileInfo.Length, null);
        }

        bool isHdf5 = read >= Hdf5Magic.Length && header.AsSpan(0, Hdf5Magic.Length).SequenceEqual(Hdf5Magic);
        bool isNetCdf = header.AsSpan(0, 4).SequenceEqual(NetCdfClassicMagic1) ||
                        header.AsSpan(0, 4).SequenceEqual(NetCdfClassicMagic2);

        if (!isHdf5 && !isNetCdf)
        {
            return new SofaValidationResult(
                false,
                "Signature HDF5/NetCDF invalide pour un fichier SOFA.",
                fileInfo.Length,
                null);
        }

        stream.Position = 0;
        int scanLength = (int)Math.Min(fileInfo.Length, 256 * 1024);
        byte[] scanBuffer = new byte[scanLength];
        int totalRead = 0;
        while (totalRead < scanLength)
        {
            int chunk = stream.Read(scanBuffer, totalRead, scanLength - totalRead);
            if (chunk == 0)
            {
                break;
            }

            totalRead += chunk;
        }

        string asciiView = Encoding.ASCII.GetString(scanBuffer, 0, totalRead);
        bool hasSofaMarker =
            asciiView.Contains("SOFAConventions", StringComparison.Ordinal) ||
            asciiView.Contains("SimpleFreeFieldHRIR", StringComparison.Ordinal) ||
            asciiView.Contains("Data.IR", StringComparison.Ordinal) ||
            asciiView.Contains("SourcePosition", StringComparison.Ordinal);

        if (!hasSofaMarker)
        {
            return new SofaValidationResult(
                false,
                "Le conteneur HDF5/NetCDF ne contient pas de métadonnées SOFA reconnues.",
                fileInfo.Length,
                null);
        }

        string convention = asciiView.Contains("SimpleFreeFieldHRIR", StringComparison.Ordinal)
            ? "SimpleFreeFieldHRIR"
            : "SOFA";

        return new SofaValidationResult(true, null, fileInfo.Length, convention);
    }
}
