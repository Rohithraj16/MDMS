using System.Text.Encodings.Web;

namespace MDMS.Infrastructure.Email;

public static class PasswordEmailTemplates
{
    public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);

    public static RenderedEmail BuildPasswordResetEmail(string resetUrl, int expiryMinutes = 30)
    {
        var encodedUrl = HtmlEncoder.Default.Encode(resetUrl);
        var subject = "Reset your MDMS password";

        var html = $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>{{subject}}</title>
            </head>
            <body style="margin:0;padding:24px;background-color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#0f172a;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:12px;overflow:hidden;">
                <tr>
                  <td style="padding:24px 28px;background:#0f172a;color:#f8fafc;">
                    <div style="font-size:13px;letter-spacing:0.08em;text-transform:uppercase;color:#93c5fd;font-weight:600;">MDMS</div>
                    <div style="font-size:18px;font-weight:700;margin-top:4px;">Meter Data Management System</div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:28px;">
                    <h1 style="margin:0 0 12px;font-size:20px;color:#0f172a;">Reset your password</h1>
                    <p style="margin:0 0 20px;font-size:15px;line-height:1.6;color:#334155;">
                      We received a request to reset the password for your MDMS account. Click the button below to choose a new password.
                    </p>
                    <p style="margin:0 0 24px;">
                      <a href="{{encodedUrl}}" style="display:inline-block;padding:12px 24px;background:#2563eb;color:#ffffff;text-decoration:none;font-weight:600;font-size:15px;border-radius:8px;">
                        Reset password
                      </a>
                    </p>
                    <p style="margin:0 0 12px;font-size:14px;line-height:1.5;color:#475569;">
                      This link will expire in <strong>{{expiryMinutes}} minutes</strong> and can only be used once.
                    </p>
                    <p style="margin:0 0 20px;font-size:13px;line-height:1.5;color:#64748b;word-break:break-all;">
                      If the button does not work, copy and paste this link into your browser:<br />
                      <a href="{{encodedUrl}}" style="color:#2563eb;">{{encodedUrl}}</a>
                    </p>
                    <hr style="border:none;border-top:1px solid #e2e8f0;margin:20px 0;" />
                    <p style="margin:0;font-size:13px;line-height:1.5;color:#64748b;">
                      If you didn't request this, you can safely ignore this email. Your password will remain unchanged.
                    </p>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;

        var text = $"""
            MDMS — Meter Data Management System

            Reset your password

            We received a request to reset the password for your MDMS account.
            Reset password link:
            {resetUrl}

            This link will expire in {expiryMinutes} minutes and can only be used once.

            If you didn't request this, you can safely ignore this email. Your password will remain unchanged.
            """;

        return new RenderedEmail(subject, html, text);
    }

    public static RenderedEmail BuildPasswordChangedEmail()
    {
        var subject = "Your MDMS password was changed";

        var html = """
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>Your MDMS password was changed</title>
            </head>
            <body style="margin:0;padding:24px;background-color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#0f172a;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:12px;overflow:hidden;">
                <tr>
                  <td style="padding:24px 28px;background:#0f172a;color:#f8fafc;">
                    <div style="font-size:13px;letter-spacing:0.08em;text-transform:uppercase;color:#93c5fd;font-weight:600;">MDMS</div>
                    <div style="font-size:18px;font-weight:700;margin-top:4px;">Meter Data Management System</div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:28px;">
                    <h1 style="margin:0 0 12px;font-size:20px;color:#0f172a;">Your password was changed</h1>
                    <p style="margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;">
                      The password for your MDMS account was recently changed and all prior sessions have been signed out.
                    </p>
                    <p style="margin:0;font-size:13px;line-height:1.5;color:#64748b;">
                      If you did not make this change, please contact your MDMS administrator immediately.
                    </p>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;

        var text = """
            MDMS — Meter Data Management System

            Your password was changed

            The password for your MDMS account was recently changed and all prior sessions have been signed out.

            If you did not make this change, please contact your MDMS administrator immediately.
            """;

        return new RenderedEmail(subject, html, text);
    }

    public static RenderedEmail BuildAccountSetupEmail(string setupUrl, int expiryMinutes = 30)
    {
        var encodedUrl = HtmlEncoder.Default.Encode(setupUrl);
        var subject = "Set up your MDMS account";

        var html = $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1.0" />
              <title>{{subject}}</title>
            </head>
            <body style="margin:0;padding:24px;background-color:#f8fafc;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;color:#0f172a;">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;margin:0 auto;background:#ffffff;border:1px solid #e2e8f0;border-radius:12px;overflow:hidden;">
                <tr>
                  <td style="padding:24px 28px;background:#0f172a;color:#f8fafc;">
                    <div style="font-size:13px;letter-spacing:0.08em;text-transform:uppercase;color:#93c5fd;font-weight:600;">MDMS</div>
                    <div style="font-size:18px;font-weight:700;margin-top:4px;">Meter Data Management System</div>
                  </td>
                </tr>
                <tr>
                  <td style="padding:28px;">
                    <h1 style="margin:0 0 12px;font-size:20px;color:#0f172a;">Set up your account</h1>
                    <p style="margin:0 0 20px;font-size:15px;line-height:1.6;color:#334155;">
                      An MDMS account has been created for you. Set your password to finish setting up your account.
                    </p>
                    <p style="margin:0 0 24px;">
                      <a href="{{encodedUrl}}" style="display:inline-block;padding:12px 24px;background:#2563eb;color:#ffffff;text-decoration:none;font-weight:600;font-size:15px;border-radius:8px;">
                        Set up account
                      </a>
                    </p>
                    <p style="margin:0 0 12px;font-size:14px;line-height:1.5;color:#475569;">
                      This link expires in <strong>{{expiryMinutes}} minutes</strong>. If you did not expect this email, you can ignore it.
                    </p>
                  </td>
                </tr>
              </table>
            </body>
            </html>
            """;

        var text = $"""
            MDMS — Meter Data Management System

            An MDMS account has been created for you. Set your password to finish setup:
            {setupUrl}

            This link expires in {expiryMinutes} minutes. If you did not expect this email, you can ignore it.
            """;

        return new RenderedEmail(subject, html, text);
    }
}
