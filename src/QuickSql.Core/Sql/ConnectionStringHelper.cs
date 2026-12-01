using System.Runtime.Versioning;
using Microsoft.Data.SqlClient;
using QuickSql.Core.Models;
using QuickSql.Core.Security;

namespace QuickSql.Core.Sql;

/// <summary>
/// Builds runtime SQL Server connection strings from a <see cref="ConnectionProfile"/>.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ConnectionStringHelper
{
    public static string Build(
        ConnectionProfile profile,
        int connectTimeoutSeconds = 5,
        string? databaseOverride = null)
    {
        ArgumentNullException.ThrowIfNull(profile);

        SqlConnectionStringBuilder builder;

        if (!string.IsNullOrWhiteSpace(profile.EncryptedCustomConnectionString))
        {
            var raw = DpapiSecretProtector.Unprotect(profile.EncryptedCustomConnectionString);
            builder = new SqlConnectionStringBuilder(raw);
        }
        else
        {
            builder = new SqlConnectionStringBuilder
            {
                DataSource = profile.Server.Trim(),
                InitialCatalog = profile.Database.Trim(),
                TrustServerCertificate = profile.TrustServerCertificate,
                Encrypt = profile.Encrypt
            };

            if (profile.AuthMode == AuthMode.WindowsIntegrated)
            {
                builder.IntegratedSecurity = true;
            }
            else
            {
                builder.IntegratedSecurity = false;
                builder.UserID = profile.Username.Trim();
                builder.Password = DpapiSecretProtector.Unprotect(profile.EncryptedPassword);
            }
        }

        if (!string.IsNullOrWhiteSpace(databaseOverride))
        {
            builder.InitialCatalog = databaseOverride.Trim();
        }

        if (connectTimeoutSeconds > 0)
        {
            builder.ConnectTimeout = connectTimeoutSeconds;
        }

        if (profile.ReadOnlyApplicationIntent)
        {
            builder.ApplicationIntent = ApplicationIntent.ReadOnly;
        }

        builder.ApplicationName = "SQuickL";
        builder.Pooling = true;
        return builder.ConnectionString;
    }
}
