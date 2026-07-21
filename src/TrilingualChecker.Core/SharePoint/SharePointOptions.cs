namespace TrilingualChecker.Core.SharePoint;

/// <summary>
/// App-only SharePoint/OneDrive configuration (SPEC v2 §2b). Secrets must come from a secret store
/// (User Secrets / Key Vault), never committed. Item IDs are used (rather than paths) to keep Graph
/// calls unambiguous; obtain them from the SharePoint URL or Graph Explorer.
/// </summary>
public sealed class SharePointOptions
{
    public const string SectionName = "SharePoint";

    // --- Azure AD app registration (application permissions, e.g. Sites.Read.All) ---
    public string TenantId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    // --- Locations ---
    /// <summary>Graph drive id that contains the masterlist and/or the document library.</summary>
    public string DriveId { get; set; } = string.Empty;
    /// <summary>DriveItem id of the Masterlist.xlsx.</summary>
    public string MasterlistItemId { get; set; } = string.Empty;
    /// <summary>DriveItem id of the folder to crawl for documents (Path B).</summary>
    public string DocumentFolderItemId { get; set; } = string.Empty;

    // --- Detection ---
    /// <summary>Optional NTextCat profile path; when present, short titles are refined (SPEC v2 §7.5).</summary>
    public string? NTextCatProfilePath { get; set; }
    public string MasterlistSheet { get; set; } = "Documents";

    public bool IsConfigured =>
        GetMissingConfigurationKeys().Count == 0;

    public IReadOnlyList<string> GetMissingConfigurationKeys()
    {
        var missing = new List<string>();
        AddIfMissing(missing, nameof(TenantId), TenantId);
        AddIfMissing(missing, nameof(ClientId), ClientId);
        AddIfMissing(missing, nameof(ClientSecret), ClientSecret);
        AddIfMissing(missing, nameof(DriveId), DriveId);
        AddIfMissing(missing, nameof(MasterlistItemId), MasterlistItemId);
        AddIfMissing(missing, nameof(DocumentFolderItemId), DocumentFolderItemId);
        AddIfMissing(missing, nameof(MasterlistSheet), MasterlistSheet);
        return missing;
    }

    private static void AddIfMissing(List<string> missing, string name, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            missing.Add(name);
        }
    }
}
