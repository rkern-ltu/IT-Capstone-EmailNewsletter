using MailKit.Net.Smtp;
using MailKit.Security;
// using Microsoft.AspNetCore.DataProtection.KeyManagement;
// using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Azure.Functions.Worker;
// using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;
// using Supabase;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
// using System;
// using static Supabase.Postgrest.Constants;

namespace EmailNewsletter;

public class EmailNewsletter
{
    private readonly ILogger _logger;

    public EmailNewsletter(ILoggerFactory loggerFactory)
    {
        _logger = loggerFactory.CreateLogger<EmailNewsletter>();
    }


    [Function("EmailNewsletter")]
    public async Task Run([TimerTrigger("0 0 8 * * 3")] TimerInfo myTimer)
    {
        _logger.LogInformation("C# Timer trigger function executed at: {executionTime}", DateTime.Now);

		var recipients = await GetSubscribers();

		foreach (var recipient in recipients)
		{
			await SendEmail(recipient);
		}
        
        if (myTimer.ScheduleStatus is not null)
        {
            _logger.LogInformation("Next timer schedule at: {nextSchedule}", myTimer.ScheduleStatus.Next);
        }
    }

	private async Task SendEmail(string email)
	{
		// getting email configuration from appsettings.json
		var mailbox = System.Environment.GetEnvironmentVariable("MAILBOX");
		var appkey = System.Environment.GetEnvironmentVariable("MAIL_KEY");

		// create email message
		var message = new MimeMessage();
		message.From.Add(new MailboxAddress("LTU Events", mailbox));
		message.To.Add(MailboxAddress.Parse(email));
		message.Subject = "Notification System Test";
		message.Body = new TextPart("plain") { Text = $"This is a test of the email notification system." };

		// create email client
		using var client = new SmtpClient(); // MailKit.Net.Smtp, not System.Net.Mail
		await client.ConnectAsync("smtp.gmail.com", 587, SecureSocketOptions.StartTls);

		// authenticate email client and send message
		await client.AuthenticateAsync(mailbox, appkey);
		await client.SendAsync(message);
		await client.DisconnectAsync(true);
	}

	private async Task<List<string>> GetSubscribers()
	{
		var url = System.Environment.GetEnvironmentVariable("DB_URL");
		var key = System.Environment.GetEnvironmentVariable("DB_KEY");

		var options = new Supabase.SupabaseOptions
		{
			AutoConnectRealtime = true
		};

		// creating the connection client
		var supabase = new Supabase.Client(url, key, options);
		await supabase.InitializeAsync();

		var response = await supabase.From<User>()
			.Select(x => new object[] {x.Email})
			.Where(x => x.Subscribed == true)
			.Get();

		var emails = response.Models.Select(x => x.Email).ToList();

		return emails;
	}
}

[Table("users")]
public class User : BaseModel
{
	//[PrimaryKey("user-id")]
	//public int UserID { get; set; }

	[Column("email")]
	public string Email { get; set; }

	[Column("subscribed")]
	public bool Subscribed { get; set; }
}