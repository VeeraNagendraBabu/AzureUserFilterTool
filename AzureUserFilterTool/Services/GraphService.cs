using System.Diagnostics;
using Azure.Identity;
using Microsoft.Graph;
using Microsoft.Graph.Models;
using Microsoft.Kiota.Abstractions;
using AzureUserFilterTool.Models;

namespace AzureUserFilterTool.Services;

public class GraphService
{
    private GraphServiceClient _graphClient;
    private readonly string _tenantId;
    private readonly string? _clientId;
    private readonly string? _clientSecret;

    public GraphService(string tenantId, string? clientId = null, string? clientSecret = null)
    {
        _tenantId = tenantId;
        _clientId = clientId;
        _clientSecret = clientSecret;
        _graphClient = CreateClient();
    }

    private GraphServiceClient CreateClient()
    {
        if (!string.IsNullOrEmpty(_clientId) && !string.IsNullOrEmpty(_clientSecret))
        {
            var credential = new ClientSecretCredential(_tenantId, _clientId, _clientSecret);
            return new GraphServiceClient(credential);
        }

        var options = new DefaultAzureCredentialOptions { TenantId = _tenantId };
        return new GraphServiceClient(new DefaultAzureCredential(options));
    }

    /// <summary>
    /// Searches for a user by email. Prompts for az login if authentication fails.
    /// </summary>
    public async Task<EntraUser?> SearchUserByEmailAsync(string email, bool fetchGroups = false)
    {
        try
        {
            return await QueryUserAsync(email, fetchGroups);
        }
        catch (AuthenticationFailedException)
        {
            Console.WriteLine();
            Console.WriteLine("  Authentication failed. You need to sign in to Azure.");
            Console.WriteLine("  Launching 'az login'...");
            Console.WriteLine();

            if (!await RunAzLoginAsync())
                return null;

            // Recreate client with fresh credentials
            _graphClient = CreateClient();

            try
            {
                return await QueryUserAsync(email, fetchGroups);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"  Still unable to authenticate: {ex.Message}");
                return null;
            }
        }
        catch (ApiException ex) when (ex.ResponseStatusCode == 401 || ex.ResponseStatusCode == 403)
        {
            Console.WriteLine();
            Console.WriteLine("  Access denied. Your account may not have the required permissions.");
            Console.WriteLine("  Required: User.Read.All and GroupMember.Read.All");
            Console.WriteLine("  Try running 'az login' with a different account, or contact your Azure admin.");
            return null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  Error querying Microsoft Graph: {ex.Message}");
            return null;
        }
    }

    private async Task<EntraUser?> QueryUserAsync(string email, bool fetchGroups)
    {
        var users = await _graphClient.Users.GetAsync(config =>
        {
            config.QueryParameters.Filter = $"mail eq '{email}' or userPrincipalName eq '{email}'";
            config.QueryParameters.Select = new[]
            {
                "id", "givenName", "surname", "mail", "userPrincipalName", "accountEnabled"
            };
            config.QueryParameters.Top = 1;
        });

        var user = users?.Value?.FirstOrDefault();
        if (user == null)
        {
            Console.WriteLine($"  No user found with email: {email}");
            return null;
        }

        var entraUser = new EntraUser
        {
            GivenName = user.GivenName,
            Surname = user.Surname,
            Email = user.Mail ?? user.UserPrincipalName,
            UserPrincipalName = user.UserPrincipalName,
            AccountEnabled = user.AccountEnabled ?? false
        };

        if (fetchGroups)
        {
            var memberOf = await _graphClient.Users[user.Id].MemberOf.GetAsync(config =>
            {
                config.QueryParameters.Top = 999;
            });

            if (memberOf?.Value != null)
            {
                foreach (var directoryObject in memberOf.Value)
                {
                    if (directoryObject is Group group && !string.IsNullOrEmpty(group.DisplayName))
                    {
                        entraUser.GroupMemberships.Add(group.DisplayName);
                    }
                }
            }
        }

        return entraUser;
    }

    private static async Task<bool> RunAzLoginAsync()
    {
        try
        {
            var process = new System.Diagnostics.Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "az",
                    Arguments = "login",
                    UseShellExecute = true
                }
            };

            process.Start();
            await process.WaitForExitAsync();

            if (process.ExitCode == 0)
            {
                Console.WriteLine("  Login successful. Retrying...\n");
                return true;
            }

            Console.WriteLine("  Login failed or was cancelled.\n");
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  Could not launch 'az login': {ex.Message}");
            Console.WriteLine("  Please install Azure CLI (https://aka.ms/installazurecli) and run 'az login' manually.\n");
            return false;
        }
    }
}
