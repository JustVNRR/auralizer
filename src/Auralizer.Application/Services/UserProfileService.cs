using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;

namespace Auralizer.Application.Services;

/// <summary>
/// Service applicatif gérant les profils d'auditeurs et la validation de leurs fichiers HRTF SOFA.
/// </summary>
public sealed class UserProfileService
{
    private readonly IUserProfileRepository _repository;
    private readonly ISofaValidator _sofaValidator;

    public UserProfileService(IUserProfileRepository repository, ISofaValidator sofaValidator)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _sofaValidator = sofaValidator ?? throw new ArgumentNullException(nameof(sofaValidator));
    }

    public Task<IReadOnlyList<UserProfile>> GetAllAsync(CancellationToken cancellationToken = default)
        => _repository.GetAllAsync(cancellationToken);

    public Task<UserProfile?> GetDefaultAsync(CancellationToken cancellationToken = default)
        => _repository.GetDefaultAsync(cancellationToken);

    public async Task<UserProfile> CreateAsync(
        string name,
        string hrtfFilePath,
        string? hrtfDisplayName = null,
        string? headphoneEqProfile = null,
        bool isDefault = false,
        CancellationToken cancellationToken = default)
    {
        EnsureValidSofa(hrtfFilePath);

        if (isDefault)
        {
            await ClearExistingDefaultsAsync(null, cancellationToken).ConfigureAwait(false);
        }

        UserProfile profile = new(
            Guid.NewGuid(),
            name,
            hrtfFilePath,
            hrtfDisplayName,
            headphoneEqProfile,
            isDefault);

        await _repository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
        return profile;
    }

    public async Task<UserProfile> UpdateAsync(
        Guid id,
        string name,
        string hrtfFilePath,
        string? hrtfDisplayName = null,
        string? headphoneEqProfile = null,
        bool isDefault = false,
        CancellationToken cancellationToken = default)
    {
        UserProfile existing = await _repository.GetByIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Profil utilisateur '{id}' introuvable.");

        EnsureValidSofa(hrtfFilePath);

        if (isDefault)
        {
            await ClearExistingDefaultsAsync(id, cancellationToken).ConfigureAwait(false);
        }

        existing.UpdateProfile(name, hrtfFilePath, hrtfDisplayName, headphoneEqProfile);
        existing.SetDefault(isDefault);

        await _repository.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
        return existing;
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
        => _repository.DeleteAsync(id, cancellationToken);

    private void EnsureValidSofa(string hrtfFilePath)
    {
        SofaValidationResult validation = _sofaValidator.Validate(hrtfFilePath);
        if (!validation.IsValid)
        {
            throw new InvalidDataException(
                validation.ErrorMessage ?? $"Fichier SOFA invalide : '{hrtfFilePath}'.");
        }
    }

    private async Task ClearExistingDefaultsAsync(Guid? excludedId, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserProfile> all = await _repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
        foreach (UserProfile other in all)
        {
            if (other.IsDefault && other.Id != excludedId)
            {
                other.SetDefault(false);
                await _repository.UpdateAsync(other, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
