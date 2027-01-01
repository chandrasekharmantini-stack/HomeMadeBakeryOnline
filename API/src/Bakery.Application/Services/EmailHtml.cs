using System.Globalization;
using System.Net;
using System.Text;
using Bakery.Application.Options;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

/// <summary>
/// Builds the shared responsive HTML shell (cream background, chocolate-brown headings) and reusable blocks.
/// Every dynamic value is HTML-encoded here, so callers pass plain text.
/// </summary>
internal sealed class EmailHtml
{
    public const string Cream = "#FFF8EE";
    public const string Chocolate = "#4E2A1E";
    public const string Caramel = "#B9772F";
    public const string Border = "#EAD9C0";
    public const string Text = "#3B2A22";
    public const string Muted = "#7A6657";

    private readonly NotificationOptions _options;
    private readonly TimeZoneInfo _zone;

    public EmailHtml(NotificationOptions options)
    {
        _options = options;
        _zone = ResolveZone(options.TimeZoneId);
    }

    public string BusinessName => string.IsNullOrWhiteSpace(_options.BusinessName) ? "Homemade Bakery" : _options.BusinessName;

    public static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    public static string Money(decimal amount) => "₹" + amount.ToString("N2", CultureInfo.InvariantCulture);

    public string When(DateTime utc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);
        var label = _zone.Id == TimeZoneInfo.Utc.Id ? "UTC" : _options.TimeZoneLabel;
        return $"{local.ToString("dd MMM yyyy, hh:mm tt", CultureInfo.InvariantCulture)} {label}".TrimEnd();
    }

    public string Page(string title, string preheader, string bodyHtml, string? footerNote = null)
    {
        var contactEmail = string.IsNullOrWhiteSpace(_options.ContactEmail) ? _options.AdminEmail : _options.ContactEmail;
        var contact = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(contactEmail)) contact.Append($"<a href=\"mailto:{E(contactEmail)}\" style=\"color:{Caramel};text-decoration:none\">{E(contactEmail)}</a>");
        if (!string.IsNullOrWhiteSpace(_options.ContactPhone))
        {
            if (contact.Length > 0) contact.Append(" &nbsp;|&nbsp; ");
            contact.Append(E(_options.ContactPhone));
        }

        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append($"<title>{E(title)}</title>");
        sb.Append("<style>@media only screen and (max-width:620px){.container{width:100%!important;border-radius:0!important}");
        sb.Append(".px{padding-left:16px!important;padding-right:16px!important}.stack{display:block!important;width:100%!important}");
        sb.Append(".hide-sm{display:none!important}}</style></head>");
        sb.Append($"<body style=\"margin:0;padding:0;background:{Cream};font-family:'Segoe UI',Arial,sans-serif;color:{Text}\">");
        sb.Append($"<div style=\"display:none;max-height:0;overflow:hidden;opacity:0\">{E(preheader)}</div>");
        sb.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{Cream}\"><tr><td align=\"center\" style=\"padding:24px 12px\">");
        sb.Append($"<table role=\"presentation\" class=\"container\" width=\"640\" cellpadding=\"0\" cellspacing=\"0\" style=\"width:640px;max-width:100%;background:#FFFFFF;border:1px solid {Border};border-radius:10px;overflow:hidden\">");
        sb.Append($"<tr><td class=\"px\" style=\"background:{Chocolate};padding:22px 32px;text-align:center\">");
        sb.Append($"<span style=\"font-family:Georgia,'Times New Roman',serif;font-size:26px;letter-spacing:1px;color:{Cream}\">{E(BusinessName)}</span>");
        sb.Append($"<div style=\"font-size:12px;color:#E8C99B;margin-top:4px\">Freshly baked, made with love at home</div></td></tr>");
        sb.Append($"<tr><td class=\"px\" style=\"padding:28px 32px 8px 32px\">");
        sb.Append($"<h1 style=\"margin:0 0 12px 0;font-family:Georgia,'Times New Roman',serif;font-size:22px;color:{Chocolate}\">{E(title)}</h1>");
        sb.Append(bodyHtml);
        sb.Append("</td></tr>");
        sb.Append($"<tr><td class=\"px\" style=\"padding:20px 32px 28px 32px;border-top:1px solid {Border};background:{Cream};font-size:12px;color:{Muted};text-align:center;line-height:1.6\">");
        if (!string.IsNullOrWhiteSpace(footerNote)) sb.Append($"<div style=\"margin-bottom:8px\">{E(footerNote)}</div>");
        if (contact.Length > 0) sb.Append($"<div>Questions? Contact us: {contact}</div>");
        sb.Append($"<div style=\"margin-top:6px\">&copy; {DateTime.UtcNow.Year} {E(BusinessName)}. This is an automated message.</div>");
        sb.Append("</td></tr></table></td></tr></table></body></html>");
        return sb.ToString();
    }

    public static string Paragraph(string text) =>
        $"<p style=\"margin:0 0 16px 0;font-size:15px;line-height:1.6\">{E(text)}</p>";

    /// <summary>Highlighted message box. <paramref name="accent"/> is a hex colour.</summary>
    public static string Callout(string text, string accent) =>
        $"<div style=\"margin:0 0 20px 0;padding:14px 16px;background:{Cream};border-left:4px solid {accent};font-size:15px;line-height:1.6;color:{Text}\">{E(text)}</div>";

    public static string SectionTitle(string text) =>
        $"<h2 style=\"margin:24px 0 8px 0;font-family:Georgia,'Times New Roman',serif;font-size:16px;color:{Chocolate};border-bottom:1px solid {Border};padding-bottom:6px\">{E(text)}</h2>";

    public static string Button(string label, string url) =>
        $"<p style=\"margin:20px 0\"><a href=\"{E(url)}\" style=\"display:inline-block;background:{Chocolate};color:{Cream};text-decoration:none;padding:12px 22px;border-radius:6px;font-size:14px\">{E(label)}</a></p>";

    /// <summary>Label/value rows. Null or blank values are skipped.</summary>
    public static string Facts(params (string Label, string? Value)[] rows)
    {
        var sb = new StringBuilder("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"font-size:14px\">");
        foreach (var (label, value) in rows)
        {
            if (string.IsNullOrWhiteSpace(value)) continue;
            sb.Append("<tr>");
            sb.Append($"<td class=\"stack\" valign=\"top\" style=\"padding:4px 12px 4px 0;width:170px;color:{Muted}\">{E(label)}:</td>");
            sb.Append($"<td class=\"stack\" valign=\"top\" style=\"padding:4px 0;color:{Text}\">{E(value)}</td>");
            sb.Append("</tr>");
        }

        return sb.Append("</table>").ToString();
    }

    public static string Totals(decimal? subTotal, decimal? deliveryCharge, decimal total, string totalLabel = "Total amount")
    {
        var sb = new StringBuilder("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin-top:12px;font-size:14px\">");
        if (subTotal.HasValue) sb.Append(TotalRow("Subtotal", Money(subTotal.Value)));
        if (deliveryCharge.HasValue) sb.Append(TotalRow("Delivery charges", Money(deliveryCharge.Value)));
        sb.Append($"<tr><td colspan=\"2\" style=\"padding-top:8px\"><table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\"><tr>");
        sb.Append($"<td style=\"background:{Chocolate};color:{Cream};padding:12px 14px;border-radius:6px 0 0 6px;font-size:15px\">{E(totalLabel)}</td>");
        sb.Append($"<td align=\"right\" style=\"background:{Chocolate};color:#FFD99A;padding:12px 14px;border-radius:0 6px 6px 0;font-size:20px;font-weight:bold\">{E(Money(total))}</td>");
        sb.Append("</tr></table></td></tr></table>");
        return sb.ToString();
    }

    private static string TotalRow(string label, string value) =>
        $"<tr><td style=\"padding:3px 0;color:{Muted}\">{E(label)}</td><td align=\"right\" style=\"padding:3px 0\">{E(value)}</td></tr>";

    private static TimeZoneInfo ResolveZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
