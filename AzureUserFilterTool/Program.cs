using Microsoft.Extensions.Configuration;
using AzureUserFilterTool.Services;

// Load configuration
var config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)
    .AddJsonFile("appsettings.json", optional: false)
    .Build();

var tenantId = config["AzureAd:TenantId"] ?? "";
var clientId = config["AzureAd:ClientId"];
var clientSecret = config["AzureAd:ClientSecret"];
var connectionString = config["SqlServer:ConnectionString"] ?? "";

// Validate config
if (string.IsNullOrWhiteSpace(tenantId) || tenantId == "YOUR_TENANT_ID")
{
    Console.WriteLine("ERROR: Please set your Azure TenantId in appsettings.json");
    return;
}

Console.WriteLine("========================================");
Console.WriteLine("  Azure Entra User Filter Tool");
Console.WriteLine("========================================");
Console.WriteLine();

// Initialize services
var graphService = new GraphService(tenantId, clientId, clientSecret);
var dbService = new DatabaseService(connectionString);

// Main menu loop
while (true)
{
    Console.WriteLine("Select an option:");
    Console.WriteLine("  1. Search user & insert into database");
    Console.WriteLine("  2. Search user & list IR/ImageRight group memberships");
    Console.WriteLine("  3. Quit");
    Console.Write("\nYour choice (1/2/3): ");

    var choice = Console.ReadLine()?.Trim();
    Console.WriteLine();

    switch (choice)
    {
        case "1":
            await SearchAndInsert(graphService, dbService, connectionString);
            break;
        case "2":
            await SearchAndListGroups(graphService);
            break;
        case "3":
        case "quit":
        case "exit":
            Console.WriteLine("Goodbye!");
            return;
        default:
            Console.WriteLine("Invalid choice. Please enter 1, 2, or 3.\n");
            break;
    }
}

// ── Option 1: Search user in Entra and insert into [dbo].[User] ──
static async Task SearchAndInsert(GraphService graphService, DatabaseService dbService, string connectionString)
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        Console.WriteLine("ERROR: SQL Server ConnectionString is not configured in appsettings.json\n");
        return;
    }

    // Ensure table exists
    Console.WriteLine("Checking database table...");
    await dbService.EnsureTableExistsAsync();

    Console.Write("Enter user email to search: ");
    var email = Console.ReadLine()?.Trim();

    if (string.IsNullOrEmpty(email))
    {
        Console.WriteLine("No email entered.\n");
        return;
    }

    Console.WriteLine($"\nSearching for '{email}' in Azure Entra...");
    var user = await graphService.SearchUserByEmailAsync(email, fetchGroups: false);

    if (user == null)
    {
        Console.WriteLine();
        return;
    }

    // Display user info
    Console.WriteLine();
    Console.WriteLine("  --- User Found ---");
    Console.WriteLine($"  Name            : {user.Name}");
    Console.WriteLine($"  Username        : {user.Username}");
    Console.WriteLine($"  Email           : {user.Email}");
    Console.WriteLine($"  IsActive        : {user.AccountEnabled}");
    Console.WriteLine();

    // Check for duplicate
    if (await dbService.UserExistsAsync(user.Email!))
    {
        Console.WriteLine($"  SKIPPED: User '{user.Email}' already exists in the database.\n");
        return;
    }

    // Confirm and save
    Console.Write("  Save this user to the database? (y/n): ");
    var answer = Console.ReadLine()?.Trim();

    if (answer?.Equals("y", StringComparison.OrdinalIgnoreCase) == true)
    {
        var saved = await dbService.InsertUserAsync(user);
        if (saved)
            Console.WriteLine("  User saved to database successfully.");
    }
    else
    {
        Console.WriteLine("  Skipped saving.");
    }

    Console.WriteLine();
}

// ── Option 2: Search user in Entra and list IR/ImageRight groups ──
static async Task SearchAndListGroups(GraphService graphService)
{
    Console.Write("Enter user email to search: ");
    var email = Console.ReadLine()?.Trim();

    if (string.IsNullOrEmpty(email))
    {
        Console.WriteLine("No email entered.\n");
        return;
    }

    Console.WriteLine($"\nSearching for '{email}' in Azure Entra...");
    var user = await graphService.SearchUserByEmailAsync(email, fetchGroups: true);

    if (user == null)
    {
        Console.WriteLine();
        return;
    }

    Console.WriteLine($"\n  User: {user.Name} ({user.Email})");
    Console.WriteLine();

    // Filter groups starting with "IR" or "ImageRight"
    var irGroups = user.GroupMemberships
        .Where(g => g.StartsWith("IR", StringComparison.OrdinalIgnoreCase) ||
                     g.StartsWith("ImageRight", StringComparison.OrdinalIgnoreCase))
        .OrderBy(g => g)
        .ToList();

    if (irGroups.Count == 0)
    {
        Console.WriteLine("  No group memberships found starting with 'IR' or 'ImageRight'.");
    }
    else
    {
        Console.WriteLine($"  IR/ImageRight Group Memberships ({irGroups.Count}):");
        foreach (var group in irGroups)
        {
            Console.WriteLine($"    - {group}");
        }
    }

    Console.WriteLine();
}
