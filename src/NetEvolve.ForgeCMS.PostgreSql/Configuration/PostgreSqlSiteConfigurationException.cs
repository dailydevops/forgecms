namespace NetEvolve.ForgeCMS.PostgreSql.Configuration;

/// <summary>The exception thrown when the <c>site_settings</c> row is missing or invalid.</summary>
/// <remarks>The counterpart of <c>SiteConfigurationException</c> of the file system provider, which is bound to a YAML file path.</remarks>
public sealed class PostgreSqlSiteConfigurationException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="PostgreSqlSiteConfigurationException"/> class.</summary>
    public PostgreSqlSiteConfigurationException()
        : this("The site configuration is invalid.") { }

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlSiteConfigurationException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    public PostgreSqlSiteConfigurationException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlSiteConfigurationException"/> class.</summary>
    /// <param name="message">What is wrong.</param>
    /// <param name="innerException">The cause.</param>
    public PostgreSqlSiteConfigurationException(string message, Exception innerException)
        : base(message, innerException) { }
}
