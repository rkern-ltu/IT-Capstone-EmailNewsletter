using Google.Protobuf;
using MailKit.Net.Smtp;
using MailKit.Security;
// using Microsoft.AspNetCore.DataProtection.KeyManagement;
// using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Azure.Functions.Worker;
// using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;
using Org.BouncyCastle.Pqc.Crypto.Lms;

// using Supabase;
using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;
using System.ComponentModel.DataAnnotations;
using static Supabase.Postgrest.Constants;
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
    public async Task Run([TimerTrigger("0 0 13 * * 0")] TimerInfo myTimer)
    {
        _logger.LogInformation("C# Timer trigger function executed at: {executionTime}", DateTime.Now);


		(List<string> recipients, List<Event> events) data = await GetData();

		if (data.events is not null && data.events.Count > 0)
		{
			// getting email configuration from envrionment variables
			var mailbox = Environment.GetEnvironmentVariable("MAILBOX");
			var appkey = Environment.GetEnvironmentVariable("MAIL_KEY");


			using var client = new SmtpClient(); // MailKit.Net.Smtp, not System.Net.Mail
			await client.ConnectAsync("smtp.gmail.com", 587, SecureSocketOptions.StartTls);
			await client.AuthenticateAsync(mailbox, appkey);


			var emailText = ComposeEmailBodyPlain(data.events);
			var emailHTML = ComposeEmailBodyHTML(data.events);

			foreach (var recipient in data.recipients)
			{
				var message = await BuildEmail(recipient, emailText, emailHTML, mailbox, appkey);

				// send message
				await client.SendAsync(message);
			}

			await client.DisconnectAsync(true);
		}

		if (myTimer.ScheduleStatus is not null)
        {
            _logger.LogInformation("Next timer schedule at: {nextSchedule}", myTimer.ScheduleStatus.Next);
        }
    }

	private string ComposeEmailBodyPlain(List<Event> events)
	{
		var text = "Upcoming Events at LTU";

		foreach (var e in events)
		{
			text += $"\n\n\n{e.EventName}:"
				+ $"\n\tDate: {e.StartDate.ToString("M/d/yyyy")} - {e.EndDate.ToString("M/d/yyyy")}"
				+ $"\n\tTime: {e.StartTime} - {e.EndTime}"
				+ $"\n\tLocation: {e.Location}"
				+ $"\n\n\t{e.EventDesc}";
		}

		return text;
	}
	
	private string ComposeEmailBodyHTML(List<Event> events)
	{
		var text =
			"""
			<table role="presentation" width="100%" cellspacing="0" cellpadding="0" border="0">
			  <tr>
				<td align="center" style="text-align: center; padding: 20px 0;">
				  <h1 style="margin: 0; text-align: center; font-family: sans-serif; color: #333333;">
					Upcoming Events at LTU
				  </h1>
				</td>
			  </tr>
			</table>
			<hr>
			""";

		foreach (var e in events)
		{
			text += $"<br> <h2>{e.EventName} </h2>"

				+ $"<p>&emsp;&emsp;<b>Date:</b> {e.StartDate.ToString("M/d/yyyy")} - {e.EndDate.ToString("M/d/yyyy")} </p>"
				+ $"<p>&emsp;&emsp;<b>Time:</b> {e.StartTime} - {e.EndTime}</p>"
				+ $"<p>&emsp;&emsp;<b>Location:</b> {e.Location}</p>"
				+ $"<br> <p>&emsp;{e.EventDesc}</p> <br>";
		}

		return text;
	}

	private async Task<MimeMessage> BuildEmail(string recipient, string bodyText, string bodyHTML, string mailbox, string appkey)
	{
		// create email message
		var message = new MimeMessage();
		message.From.Add(new MailboxAddress("LTU Events", mailbox));
		message.To.Add(MailboxAddress.Parse(recipient));
		message.Subject = "Weekly Newsletter - LTU Events";

		var bodyBuilder = new BodyBuilder();
		bodyBuilder.HtmlBody = bodyHTML;
		bodyBuilder.TextBody = bodyText;

		message.Body = bodyBuilder.ToMessageBody();

		return message;
	}

	private async Task<(List<string>, List<Event>)> GetData()
	{
		var url = Environment.GetEnvironmentVariable("DB_URL");
		var key = Environment.GetEnvironmentVariable("DB_KEY");

		var options = new Supabase.SupabaseOptions
		{
			AutoConnectRealtime = true
		};

		// creating the connection client
		var supabase = new Supabase.Client(url, key, options);
		await supabase.InitializeAsync();

		var subscribers = await GetSubscribers(supabase);

		var events = await GetWeeklyEvents(supabase);

		return (subscribers, events);
	}

	private async Task<List<Event>> GetWeeklyEvents(Supabase.Client supabase)
	{	 
		//TimeZoneInfo targetZone = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
		//DateTimeOffset targetTimeOffset = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, targetZone);

		var today = DateTime.Today;

		var response = await supabase.From<Event>()
			.Where(x =>
					(x.EndDate >= today) // excludes already-ended events
				&&	(x.PromotionStart == null || x.PromotionStart <= today) // excludes non-promoted events
				&&	(x.StartDate <= today.AddDays(6)) // selects anything left that starts before next week
			)
			.Order(x => x.StartDate, Ordering.Ascending)
			.Order(x => x.StartTime, Ordering.Ascending)
			.Get();

		return response.Models;
	}

	private async Task<List<string>> GetSubscribers(Supabase.Client supabase)
	{
		var response = await supabase.From<User>()
			.Select(x => new object[] { x.Email })
			.Where(x => x.Subscribed == true)
			.Get();

		var emails = response.Models.Select(x => x.Email).ToList();

		return emails;
	}

}

// This class contains data from a database row
[Table("events")]
public class Event : BaseModel
{
	//[PrimaryKey("event-id")]
	//public int EventID { get; set; }

	[Column("event-name")]
	[Required(ErrorMessage = "This is a Required Field")]
	public string EventName { get; set; }

	[Column("event-desc")]
	public string? EventDesc { get; set; }

	[Column("start-date")]
	[Required(ErrorMessage = "This is a Required Field")]
	public DateTime StartDate { get; set; }

	[Column("end-date")]
	[Required(ErrorMessage = "This is a Required Field")]
	public DateTime EndDate { get; set; }

	[Column("start-time")]
	[Required(ErrorMessage = "This is a Required Field")]
	public TimeOnly StartTime { get; set; }

	[Column("end-time")]
	[Required(ErrorMessage = "This is a Required Field")]
	public TimeOnly EndTime { get; set; }

	[Column("promotion-start")]
	public DateTime? PromotionStart { get; set; }

	[Column("location")]
	[Required(ErrorMessage = "This is a Required Field")]
	public string Location { get; set; }

	//[Column("organization")]
	//public string? Organization { get; set; }

	//[Column("owner")]
	//public string? Owner { get; set; }

	//[Column("submitted-by")]
	//public string? SubmittedBy { get; set; }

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