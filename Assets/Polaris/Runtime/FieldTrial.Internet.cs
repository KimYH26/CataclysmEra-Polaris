using System;
using System.Threading.Tasks;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace Polaris
{
    public sealed partial class FieldTrial
    {
        internal sealed partial class Party
        {
            // A cancelled SDK request can still finish after returning to camp.
            // Only the current attempt may create a driver or change the room UI.
            int attempt;
            string pendingCode;
            internal bool Connecting { get; private set; }
            internal string JoinCode { get; private set; }

            internal static string NormalizeCode(string input)
            {
                string code = (input ?? "").Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant();
                if (code.Length < 4 || code.Length > 16) return null;
                foreach (char c in code)
                    if (!(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9')) return null;
                return code;
            }

            internal async Task OpenInternet(bool host, string input)
            {
                if (Online || Connecting || f.Run.Phase == ExpeditionPhase.InField) return;
                string code = NormalizeCode(input);
                if (!host && code == null)
                {
                    Notice = "Enter the room code from the host.";
                    return;
                }

                int current = ++attempt;
                Connecting = true;
                deadline = Time.realtimeSinceStartup + 60;
                Notice = "Signing in for online play...";
                try
                {
                    if (UnityServices.State != ServicesInitializationState.Initialized)
                        await UnityServices.InitializeAsync();
                    if (current != attempt) return;
                    if (!AuthenticationService.Instance.IsSignedIn)
                        await AuthenticationService.Instance.SignInAnonymouslyAsync();
                    if (current != attempt) return;

                    var service = RelayService.Instance;
                    RelayServerData data;
                    if (host)
                    {
                        Notice = "Creating a private room...";
                        var allocation = await service.CreateAllocationAsync(3);
                        if (current != attempt) return;
                        code = await service.GetJoinCodeAsync(allocation.AllocationId);
                        if (current != attempt) return;
                        data = allocation.ToRelayServerData("dtls");
                    }
                    else
                    {
                        Notice = "Looking up the room...";
                        var allocation = await service.JoinAllocationAsync(code);
                        if (current != attempt) return;
                        data = allocation.ToRelayServerData("dtls");
                    }
                    pendingCode = host ? code : null;
                    Attach(host, new PartyWire(host, "", relay: data));
                }
                catch (Exception error)
                {
                    if (current != attempt) return;
                    Dispose();
                    Notice = InternetError(error);
                }
            }

            // Publish the code only after the host has bound its allocation.
            bool CheckRelay()
            {
                switch (wire.RelayStatus)
                {
                    case RelayConnectionStatus.AllocationInvalid:
                        Close("Internet room expired or disconnected. Create or join a new room.");
                        return false;
                    case RelayConnectionStatus.Established when !Guest && Connecting:
                        JoinCode = pendingCode;
                        Connecting = false;
                        Notice = "Internet room   /   Share the code with friends.";
                        Lobby();
                        break;
                }
                return true;
            }

            static string InternetError(Exception error)
            {
                if (error is RelayServiceException relay)
                {
                    switch (relay.Reason)
                    {
                        case RelayExceptionReason.InvalidArgument:
                        case RelayExceptionReason.InvalidRequest:
                        case RelayExceptionReason.JoinCodeNotFound:
                        case RelayExceptionReason.AllocationNotFound:
                        case RelayExceptionReason.EntityNotFound:
                        case RelayExceptionReason.Gone:
                            return "Code invalid, expired or room full. Check with the host.";
                        case RelayExceptionReason.RateLimited:
                            return "Too many attempts. Wait a moment and retry.";
                        case RelayExceptionReason.InactiveProject:
                        case RelayExceptionReason.PaymentRequired:
                        case RelayExceptionReason.Forbidden:
                            return "Online rooms unavailable for this project. Check service access or use LAN.";
                    }
                    return $"Could not open room ({relay.Reason}). Check the connection and code.";
                }
                if (error is RequestFailedException request)
                    return $"Online sign-in failed ({request.ErrorCode}). Check your internet connection and retry.";
                return "Internet setup failed. Check the connection and Unity Cloud project, or use LAN.";
            }
        }
    }
}
