namespace Auralizer.Domain.Entities;

/// <summary>
/// Profil d'auditeur associant un profil HRTF au format SOFA et une éventuelle égalisation casque.
/// </summary>
public sealed class UserProfile
{
    private UserProfile()
    {
        Name = string.Empty;
        HrtfFilePath = string.Empty;
    }

    public UserProfile(
        Guid id,
        string name,
        string hrtfFilePath,
        string? hrtfDisplayName = null,
        string? headphoneEqProfile = null,
        bool isDefault = false,
        DateTimeOffset? createdAtUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(hrtfFilePath);

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        Name = name.Trim();
        HrtfFilePath = hrtfFilePath.Trim();
        HrtfDisplayName = string.IsNullOrWhiteSpace(hrtfDisplayName) ? null : hrtfDisplayName.Trim();
        HeadphoneEqProfile = string.IsNullOrWhiteSpace(headphoneEqProfile) ? null : headphoneEqProfile.Trim();
        IsDefault = isDefault;
        CreatedAtUtc = createdAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string HrtfFilePath { get; private set; }

    public string? HrtfDisplayName { get; private set; }

    public string? HeadphoneEqProfile { get; private set; }

    public bool IsDefault { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void UpdateProfile(
        string name,
        string hrtfFilePath,
        string? hrtfDisplayName,
        string? headphoneEqProfile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(hrtfFilePath);

        Name = name.Trim();
        HrtfFilePath = hrtfFilePath.Trim();
        HrtfDisplayName = string.IsNullOrWhiteSpace(hrtfDisplayName) ? null : hrtfDisplayName.Trim();
        HeadphoneEqProfile = string.IsNullOrWhiteSpace(headphoneEqProfile) ? null : headphoneEqProfile.Trim();
    }

    public void SetDefault(bool isDefault)
    {
        IsDefault = isDefault;
    }
}
