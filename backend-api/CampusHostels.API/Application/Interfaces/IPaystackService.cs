using System.Threading.Tasks;

namespace CampusHostels.API.Application.Interfaces;

public interface IPaystackService
{
    Task<(string AuthorizationUrl, string Reference)> InitializeTransactionAsync(decimal amount, string email, string callbackUrl, string reference, string currency = "GHS", object? metadata = null);
    /// <summary>
    /// Asks Paystack for the outcome of a transaction. <c>Amount</c> is in major units (e.g. GHS, not pesewas)
    /// and <c>Currency</c> is the currency Paystack actually charged; both must be checked by the caller.
    /// </summary>
    Task<(bool IsValid, string? Channel, string? GatewayResponse, decimal? Amount, string? Currency)> VerifyTransactionAsync(string reference);
    Task<bool> ValidateWebhookSignatureAsync(string payload, string signatureHeader);
}
