using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace DE.Server.Auth
{
    public sealed class LoginAuthValidationRequest
    {
        [JsonPropertyName("account")]
        public string Account { get; set; } = string.Empty;

        [JsonPropertyName("password")]
        public string Password { get; set; } = string.Empty;

        [JsonPropertyName("gateServerIds")]
        public List<string> GateServerIds { get; set; } = new List<string>();
    }

    public sealed class LoginAuthValidationResult
    {
        [JsonPropertyName("isSuccess")]
        public bool IsSuccess { get; set; }

        [JsonPropertyName("statusCode")]
        public int StatusCode { get; set; }

        [JsonPropertyName("error")]
        public string Error { get; set; } = string.Empty;

        [JsonPropertyName("gateServerId")]
        public string GateServerId { get; set; } = string.Empty;

        [JsonPropertyName("account")]
        public string Account { get; set; } = string.Empty;
    }

    public static class LoginAuthValidator
    {
        public static LoginAuthValidationResult Validate(string account, string password)
        {
            var normalizedAccount = AccountCollection.NormalizeAccount(account);
            if (string.IsNullOrEmpty(normalizedAccount) || string.IsNullOrWhiteSpace(password))
            {
                return new LoginAuthValidationResult
                {
                    StatusCode = 401,
                    Error = "invalid account or password",
                };
            }

            return new LoginAuthValidationResult
            {
                IsSuccess = true,
                StatusCode = 200,
                Account = normalizedAccount,
            };
        }
    }
}
