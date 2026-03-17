namespace AzureUserFilterTool.Models;

public class EntraUser
{
    public string? GivenName { get; set; }
    public string? Surname { get; set; }
    public string? Email { get; set; }
    public string? UserPrincipalName { get; set; }
    public bool AccountEnabled { get; set; }
    public List<string> GroupMemberships { get; set; } = new();

    /// <summary>
    /// Name in "Surname,GivenName" format to match the [User] table.
    /// </summary>
    public string Name => $"{Surname},{GivenName}";

    /// <summary>
    /// Username derived from UserPrincipalName (part before @).
    /// </summary>
    public string Username
    {
        get
        {
            var upn = UserPrincipalName ?? Email ?? "";
            var atIndex = upn.IndexOf('@');
            return atIndex > 0 ? upn[..atIndex] : upn;
        }
    }
}
