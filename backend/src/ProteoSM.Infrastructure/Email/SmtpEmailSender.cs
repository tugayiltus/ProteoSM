using System.Net;
using Microsoft.Extensions.Options;
using ProteoSM.Application.Abstractions;
using ProteoSM.Application.Common;
using ProteoSM.Domain.Notifications;
using ProteoSM.Infrastructure.Net;

namespace ProteoSM.Infrastructure.Email;

/// <summary>
/// Production <see cref="IEmailSender"/>: MailKit over SMTP (ADR-0015), with the active panel settings or else the
/// <c>Email:From</c> + <c>Email:Smtp</c> environment settings (<see cref="ActiveSmtpEndpointProvider"/>).
/// </summary>
internal sealed class SmtpEmailSender(IOptionsMonitor<EmailOptions> options, ActiveSmtpEndpointProvider endpoints) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var timeout = options.CurrentValue.Smtp.EffectiveTimeout;

        // The lookup is inside the try too: a bad Email:From or a database error must reach last_error sanitized.
        SmtpEndpoint? endpoint = null;
        try
        {
            endpoint = await endpoints.GetAsync(cancellationToken);

            // The environment host is the operator's own choice and connects as it always has; an admin-chosen panel host
            // connects only to addresses OutboundTargetPolicy allows, checked again at each send.
            Func<IPAddress, bool>? isAllowedTarget = endpoint.CheckTarget ? OutboundTargetPolicy.IsAllowed : null;
            await SmtpMailClient.SendAsync(endpoint, message, timeout, cancellationToken, isAllowedTarget);
        }
        catch (SmtpStageException failure) when (failure.Inner is TimeoutException && failure.Inner.Message == SmtpMailClient.DeadlineMessage(timeout))
        {
            // Our own deadline, not a host shutdown: an ordinary, retryable send failure.
            throw new InvalidOperationException(failure.Inner.Message);
        }
        catch (SmtpStageException failure)
        {
            // No inner exception kept: a caller that logs this (e.g. ILogger.LogError(exception, ...)) must never
            // be able to print the original, unsanitized message (which could echo the password) via
            // Exception.ToString()'s inner-exception chain.
            throw new InvalidOperationException(LastError(failure.Inner, endpoint));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new InvalidOperationException(LastError(exception, endpoint));
        }
    }

    // Redact at full length, then cut: a cut first could leave part of a secret that no longer matches.
    // Without an endpoint (the lookup failed) there is no password in play to redact; the sanitizer still runs.
    private static string LastError(Exception exception, SmtpEndpoint? endpoint)
    {
        var text = SecretRedactor.Redact(ErrorSanitizer.Sanitize(exception, int.MaxValue), endpoint?.UserName, endpoint?.Password);
        return text.Length > EmailDelivery.LastErrorMaxLength ? text[..EmailDelivery.LastErrorMaxLength] : text;
    }
}
