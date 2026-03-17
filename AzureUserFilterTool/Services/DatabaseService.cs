using Microsoft.Data.SqlClient;
using AzureUserFilterTool.Models;

namespace AzureUserFilterTool.Services;

public class DatabaseService
{
    private readonly string _connectionString;

    public DatabaseService(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>
    /// Creates the [User] table if it doesn't exist (matches production schema).
    /// </summary>
    public async Task EnsureTableExistsAsync()
    {
        const string sql = @"
            IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'User')
            BEGIN
                CREATE TABLE [dbo].[User] (
                    Id          INT IDENTITY(1,1) PRIMARY KEY,
                    Name        NVARCHAR(256) NOT NULL,
                    Username    NVARCHAR(256) NOT NULL,
                    Email       NVARCHAR(256) NOT NULL,
                    IsActive    BIT NOT NULL DEFAULT 1,
                    BizagiId    NVARCHAR(256) NULL,
                    CONSTRAINT UQ_User_Email UNIQUE (Email)
                );
                PRINT 'Table [User] created.';
            END";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Checks if a user already exists by email.
    /// </summary>
    public async Task<bool> UserExistsAsync(string email)
    {
        const string sql = "SELECT COUNT(1) FROM [dbo].[User] WHERE Email = @Email";

        await using var conn = new SqlConnection(_connectionString);
        await conn.OpenAsync();
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Email", email);
        var count = (int)(await cmd.ExecuteScalarAsync())!;
        return count > 0;
    }

    /// <summary>
    /// Inserts the user record into [dbo].[User].
    /// </summary>
    public async Task<bool> InsertUserAsync(EntraUser user)
    {
        const string sql = @"
            INSERT INTO [dbo].[User] ([Name], [Username], [Email], [IsActive], [BizagiId])
            VALUES (@Name, @Username, @Email, @IsActive, NULL)";

        try
        {
            await using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn);

            cmd.Parameters.AddWithValue("@Name", user.Name);
            cmd.Parameters.AddWithValue("@Username", user.Username);
            cmd.Parameters.AddWithValue("@Email", user.Email!);
            cmd.Parameters.AddWithValue("@IsActive", user.AccountEnabled ? 1 : 0);

            await cmd.ExecuteNonQueryAsync();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  Database error: {ex.Message}");
            return false;
        }
    }
}
