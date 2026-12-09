using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DE.Server.Auth;

namespace DE.Server.NativeBridge
{
    public sealed class LoginServerRuntimeState
    {
        private readonly ManagedRuntimeState _managedRuntimeState;
        private readonly Dictionary<string, string> _accountToGateServerId = new(StringComparer.Ordinal);

        public LoginServerRuntimeState(ManagedRuntimeState managedRuntimeState)
        {
            _managedRuntimeState = managedRuntimeState ?? throw new ArgumentNullException(nameof(managedRuntimeState));
        }

        /// <summary>
        /// Validates credentials and database existence without reading or changing account routes.
        /// </summary>
        public async Task<LoginAuthValidationResult> ValidateAuthAsync(LoginAuthValidationRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var result = LoginAuthValidator.Validate(request.Account, request.Password);
            if (!result.IsSuccess || !_managedRuntimeState.ClusterConfig.Database.Enabled)
            {
                return result;
            }

            var databaseService = _managedRuntimeState.DatabaseService;
            using (var cancellation = databaseService.CreateOperationCancellation())
            {
                if (await AccountCollection.ExistsAsync(databaseService, result.Account, cancellation.Token))
                {
                    return result;
                }
            }

            return new LoginAuthValidationResult
            {
                StatusCode = 401,
                Error = "account not found",
            };
        }

        /// <summary>
        /// Runs on the I/O thread after successful authentication and records a route before native admission starts.
        /// Existing routes remain assigned even when their Gate becomes unavailable.
        /// </summary>
        public LoginAuthValidationResult SelectGate(string account, IReadOnlyList<string> availableGateServerIds)
        {
            var normalizedAccount = AccountCollection.NormalizeAccount(account);
            if (string.IsNullOrEmpty(normalizedAccount))
            {
                throw new ArgumentException("Authenticated account is empty.", nameof(account));
            }

            var availableGates = new List<string>();
            if (availableGateServerIds != null)
            {
                foreach (var gateServerId in availableGateServerIds)
                {
                    if (!string.IsNullOrWhiteSpace(gateServerId) && !availableGates.Contains(gateServerId))
                    {
                        availableGates.Add(gateServerId);
                    }
                }
            }

            if (_accountToGateServerId.TryGetValue(normalizedAccount, out var assignedGateServerId))
            {
                if (!availableGates.Contains(assignedGateServerId))
                {
                    return new LoginAuthValidationResult
                    {
                        StatusCode = 503,
                        Error = "assigned gate unavailable",
                        GateServerId = assignedGateServerId,
                        Account = normalizedAccount,
                    };
                }
            }
            else
            {
                if (availableGates.Count == 0)
                {
                    return new LoginAuthValidationResult
                    {
                        StatusCode = 503,
                        Error = "gate routing unavailable",
                        Account = normalizedAccount,
                    };
                }

                assignedGateServerId = availableGates[Random.Shared.Next(availableGates.Count)];
                _accountToGateServerId.Add(normalizedAccount, assignedGateServerId);
            }

            return new LoginAuthValidationResult
            {
                IsSuccess = true,
                StatusCode = 200,
                GateServerId = assignedGateServerId,
                Account = normalizedAccount,
            };
        }

        /// <summary>
        /// Ends the Login runtime. Account routes are retained for this runtime's entire lifetime.
        /// </summary>
        public void Uninitialize()
        {
        }
    }
}
