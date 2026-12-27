using HeritageTrail.Web.Configuration;

namespace HeritageTrail.Web.Infrastructure.Email;

/// <summary>Operator-only check. Does not start the site, touch MongoDB or send a message.</summary>
public static class MailCheck
{
    public static async Task<int> RunAsync(IConfiguration config)
    {
        try
        {
            var site = IntegrationConfiguration.HttpUri(config["HT_PUBLIC_URL"] ?? "", "HT_PUBLIC_URL");
            if (site.AbsolutePath != "/") throw new InvalidOperationException("HT_PUBLIC_URL must be an origin.");
            if (site.IsLoopback)
                Console.WriteLine("Local links only. Open email on the computer running HeritageTrail.");
            else if (site.Scheme != "https")
                throw new InvalidOperationException("Use HTTPS for external reset links.");
            else Console.WriteLine("Check that the recipient can open " + site.GetLeftPart(UriPartial.Authority));
            var settings = IntegrationConfiguration.Email(config);
            if (settings is null)
            {
                Console.Error.WriteLine("Email disabled. Set GMAIL_ADDRESS and GMAIL_APP_PASSWORD in the private mail file.");
                return 2;
            }
            await new GmailEmailSender(settings).CheckLoginAsync();
            Console.WriteLine("Gmail accepted the SMTP login over STARTTLS. No mail sent. Inbox delivery remains unverified.");
            return 0;
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        catch (MailKit.Security.AuthenticationException)
        {
            Console.Error.WriteLine("SMTP refused login. Check the sender credentials.");
            return 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SMTP check failed ({ex.GetType().Name}). Check DNS, SMTP port and TLS.");
            return 4;
        }
    }
}
