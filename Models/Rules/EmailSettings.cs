namespace DefaulterDetectionSystem.Models;

public sealed class EmailSettings
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string From { get; set; } = "";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string PublicBaseUrl { get; set; } = "";
    /// <summary>Development fallback: when Host is empty, emails are written as .eml files to this folder.</summary>
    public string PickupDirectory { get; set; } = "";
}
