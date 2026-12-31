namespace McOfflineLauncher.Models;

public sealed class YggdrasilProfile
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? Id : Name;
}

public sealed class YggdrasilSession
{
    public string ApiUrl { get; set; } = string.Empty;
    public string ServerName { get; set; } = string.Empty;
    public string PrefetchedMetaBase64 { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string ClientToken { get; set; } = string.Empty;
    public string SelectedProfileId { get; set; } = string.Empty;
    public string SelectedProfileName { get; set; } = string.Empty;
    public List<YggdrasilProfile> AvailableProfiles { get; set; } = [];

    public bool IsLoggedIn =>
        !string.IsNullOrWhiteSpace(ApiUrl) &&
        !string.IsNullOrWhiteSpace(AccessToken) &&
        !string.IsNullOrWhiteSpace(SelectedProfileId) &&
        !string.IsNullOrWhiteSpace(SelectedProfileName);
}
