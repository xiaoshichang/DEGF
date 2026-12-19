using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using Assets.Scripts.DE.Client.Core;
using DE.Client.Entities;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Share;
using DE.Share.Rpc;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    [Serializable]
    public sealed class AuthAccountInfo
    {
        public string Account;
        public string ServerId;
        public ulong SessionId;
        public uint Conv;
        public string AuthHost;
        public int AuthPort;
        public string ClientHost;
        public int ClientPort;
        public Guid AvatarId;
        public ClientPlayerAvatar Avatar
        {
            get
            {
                var avatar = GameInstance.Instance?.PlayerAvatar;
                return avatar != null && avatar.Guid == AvatarId ? avatar : null;
            }
        }
    }

    public enum AuthState
    {
        Idle = 0,
        HttpAuthenticating = 1,
        KcpConnecting = 2,
        HandShaking = 3,
        LoggingIn = 4,
        Authenticated = 5,
        LoggingOut = 6,
    }

    [Serializable]
    public sealed class AuthHttpRequestDto
    {
        public int version;
        public string requestID;
        public string account;
        public string password;
    }

    [Serializable]
    public sealed class AuthHttpResponseDto
    {
        public int version;
        public string requestID;
        public string account;
        public string gateServerId;
        public string clientHost;
        public string sessionId;
        public uint conv;
        public int clientPort;
        public string admissionToken;
        public string expiresAtUtc;
        public string error;
        public string code;
    }

    public partial class AuthModule
    {
        private const string LogTag = "AuthModule";
        private const int LoginStageTimeoutSeconds = 15;

        public static AuthModule Instance;

        public AuthState State => _State;
        private bool IsLoggingIn => _State is AuthState.HttpAuthenticating or AuthState.KcpConnecting or AuthState.HandShaking or AuthState.LoggingIn;
        public bool IsBusy => IsLoggingIn || _State == AuthState.LoggingOut;
        public bool IsAuthenticated => _State == AuthState.Authenticated;
        public AuthAccountInfo CurrentAccountInfo => _CurrentAccountInfo;
        public Type AvatarType => ClientEntityFactory.PlayerAvatarType;
        public string LoginUrl { get; set; } = "http://127.0.0.1:4100/api/auth";
        public event Action<AuthAccountInfo> AvatarUpdated;

        public void Init()
        {
            _IsInitialized = true;
            _SetState(AuthState.Idle);
            _ReceiveBuffer.Clear();
            DELogger.Info(LogTag, "AuthModule initialized.");
        }

        public void UnInit()
        {
            _IsInitialized = false;
            _PendingRequestId = Guid.Empty;
            _ReceiveBuffer.Clear();
            _AdmissionToken = null;
            _PendingAccount = string.Empty;
            GameInstance.Instance?.ClearPlayerAvatar();
            _CurrentAccountInfo = null;
            if (NetworkModule.Instance != null)
            {
                NetworkModule.Instance.Disconnect();
            }
            _SetState(AuthState.Idle);
            if (_PendingRequestId == Guid.Empty)
            {
                _ClearLoginCallbacks();
            }
            DELogger.Info(LogTag, "AuthModule uninitialized.");
        }

        public void Login(
            string account,
            string password,
            Action<AuthState> onStateChanged = null,
            Action<AuthAccountInfo> onSucceeded = null,
            Action<string> onFailed = null,
            string loginUrlOverride = null)
        {
            if (!_IsInitialized)
            {
                _NotifyLoginFailedImmediately(onFailed, "Login failed because AuthModule is not initialized.");
                return;
            }

            if (NetworkModule.Instance == null)
            {
                _NotifyLoginFailedImmediately(onFailed, "Login failed because NetworkModule is not initialized.");
                return;
            }

            if (IsBusy || IsAuthenticated || _ReturningToLogin)
            {
                _NotifyLoginFailedImmediately(onFailed, "Login ignored because auth flow is already in progress.");
                return;
            }

            var normalizedAccount = account == null ? string.Empty : account.Trim();
            var normalizedPassword = password == null ? string.Empty : password.Trim();
            if (string.IsNullOrEmpty(normalizedAccount) || string.IsNullOrEmpty(normalizedPassword))
            {
                _NotifyLoginFailedImmediately(onFailed, "Login failed because account or password is empty.");
                return;
            }

            _PendingRequestId = Guid.Empty;
            NetworkModule.Instance.Disconnect();

            _ReceiveBuffer.Clear();
            GameInstance.Instance?.ClearPlayerAvatar();
            _CurrentAccountInfo = null;
            _PendingAccount = normalizedAccount;
            _AdmissionToken = null;
            _PendingStateChangedCallback = onStateChanged;
            _PendingSucceededCallback = onSucceeded;
            _PendingFailedCallback = onFailed;
            var requestId = Guid.NewGuid();
            _PendingRequestId = requestId;
            if (!Uri.TryCreate(loginUrlOverride ?? LoginUrl, UriKind.Absolute, out var loginUri)
                || loginUri.UserInfo.Length != 0 || loginUri.Port == 0
                || (loginUri.Scheme != Uri.UriSchemeHttp && loginUri.Scheme != Uri.UriSchemeHttps))
            {
                _FailAuth("Login failed because LoginUrl must be an absolute HTTP or HTTPS URL.");
                return;
            }

            _SetState(AuthState.HttpAuthenticating);
            if (!_IsCurrentRequest(requestId) || _State != AuthState.HttpAuthenticating)
            {
                return;
            }

            var requestBody = JsonUtility.ToJson(new AuthHttpRequestDto
            {
                version = 1,
                requestID = requestId.ToString("D"),
                account = normalizedAccount,
                password = normalizedPassword,
            });

            DELogger.Info(
                LogTag,
                "Begin HTTP auth, account=" + normalizedAccount + ", endpoint=" + loginUri + ".");

            HttpRequest.PostAsync(
                loginUri.AbsoluteUri,
                requestBody,
                response => _HandleAuthHttpResponse(requestId, loginUri, loginUrlOverride != null, response),
                timeoutSeconds: LoginStageTimeoutSeconds);
        }

        private bool _IsCurrentRequest(Guid requestId)
        {
            return _IsInitialized && requestId != Guid.Empty && requestId == _PendingRequestId;
        }

        private void _HandleAuthHttpResponse(Guid requestId, Uri loginUri, bool overrideLogin, HttpResponse response)
        {
            if (!_IsCurrentRequest(requestId) || _State != AuthState.HttpAuthenticating)
            {
                return;
            }

            if (response == null)
            {
                _FailAuth("HTTP auth failed because response is null.");
                return;
            }

            AuthHttpResponseDto responseDto = null;
            if (!string.IsNullOrWhiteSpace(response.Text))
            {
                try
                {
                    responseDto = JsonUtility.FromJson<AuthHttpResponseDto>(response.Text);
                }
                catch (Exception exception)
                {
                    DELogger.Warn(LogTag, "Parse HTTP auth response failed: " + exception.Message);
                }
            }

            if (responseDto != null && (responseDto.version != 1
                || !string.Equals(responseDto.requestID, requestId.ToString("D"), StringComparison.Ordinal)))
            {
                _FailAuth("HTTP auth failed because response version or requestID mismatched.");
                return;
            }

            if (!response.IsSuccess)
            {
                var errorMessage = responseDto == null || string.IsNullOrWhiteSpace(responseDto.error)
                    ? (string.IsNullOrWhiteSpace(response.Error) ? "HTTP auth request failed." : response.Error)
                    : responseDto.error;
                _FailAuth("HTTP auth failed, statusCode=" + response.StatusCode + ", code=" + responseDto?.code + ", error=" + errorMessage + ".");
                return;
            }

            if (responseDto == null)
            {
                _FailAuth("HTTP auth failed because response json is invalid.");
                return;
            }

            if (!string.Equals(responseDto.account, _PendingAccount, StringComparison.Ordinal))
            {
                _FailAuth("HTTP auth failed because response account mismatched.");
                return;
            }

            if (!ulong.TryParse(responseDto.sessionId, NumberStyles.None, CultureInfo.InvariantCulture, out var sessionId)
                || sessionId == 0 || responseDto.conv == 0 || responseDto.clientPort <= 0 || responseDto.clientPort > ushort.MaxValue
                || string.IsNullOrWhiteSpace(responseDto.gateServerId) || string.IsNullOrWhiteSpace(responseDto.clientHost)
                || !_TryParseAdmissionToken(responseDto.admissionToken, out var admissionToken)
                || !DateTimeOffset.TryParse(responseDto.expiresAtUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out _))
            {
                _FailAuth("HTTP auth failed because response fields are invalid.");
                return;
            }

            // 联调时仅替换回环 Gate 的主机，保留服务端分配的端口和独立部署的 Gate 地址。
            string gateHost = responseDto.clientHost;
            if (overrideLogin && (string.Equals(gateHost, "localhost", StringComparison.OrdinalIgnoreCase)
                || IPAddress.TryParse(gateHost, out var ip) && IPAddress.IsLoopback(ip)))
            {
                gateHost = loginUri.DnsSafeHost;
            }

            _AdmissionToken = admissionToken;
            _CurrentAccountInfo = new AuthAccountInfo
            {
                Account = _PendingAccount,
                ServerId = responseDto.gateServerId,
                SessionId = sessionId,
                Conv = responseDto.conv,
                AuthHost = loginUri.Host,
                AuthPort = loginUri.Port,
                ClientHost = gateHost,
                ClientPort = responseDto.clientPort,
            };

            DELogger.Info(
                LogTag,
                "HTTP auth succeeded, account=" + _CurrentAccountInfo.Account + ", gate=" + _CurrentAccountInfo.ServerId + ", sessionId=" + _CurrentAccountInfo.SessionId + ", conv=" + _CurrentAccountInfo.Conv + ", clientPort=" + _CurrentAccountInfo.ClientPort + ".");

            _SetState(AuthState.KcpConnecting);
            if (!_IsCurrentRequest(requestId) || _State != AuthState.KcpConnecting)
            {
                return;
            }

            KcpSessionCallback sessionCallback = new KcpSessionCallback();
            sessionCallback.OnRegistered = () =>
            {
                if (_IsCurrentRequest(requestId))
                {
                    _OnKcpSessionRegistered();
                }
            };
            sessionCallback.OnReceive = data =>
            {
                if (_IsCurrentRequest(requestId))
                {
                    _OnKcpReceive(data);
                }
            };
            sessionCallback.OnDisconnected = () =>
            {
                if (_IsCurrentRequest(requestId))
                {
                    _OnKcpSessionDisconnected();
                }
            };

            NetworkModule.Instance.KcpConnectTo(
                new DnsEndPoint(_CurrentAccountInfo.ClientHost, _CurrentAccountInfo.ClientPort),
                _CurrentAccountInfo.Conv,
                sessionCallback);
        }

        public bool SendAvatarServerRpc(uint methodId, byte[] argsPayload)
        {
            if (!IsAuthenticated || _CurrentAccountInfo == null || _CurrentAccountInfo.Avatar == null)
            {
                DELogger.Warn(LogTag, "SendAvatarServerRpc ignored because auth is not completed.");
                return false;
            }

            if (NetworkModule.Instance == null || !NetworkModule.Instance.IsConnected)
            {
                DELogger.Warn(LogTag, "SendAvatarServerRpc ignored because network is not connected.");
                return false;
            }

            MessageDef.AvatarRpc rpc = new MessageDef.AvatarRpc();
            rpc.Version = MessageDef.AvatarRpc.CurrentVersion;
            rpc.Reserved = 0;
            rpc.AvatarId = _CurrentAccountInfo.AvatarId;
            rpc.MethodId = methodId;
            rpc.ArgsPayload = argsPayload ?? Array.Empty<byte>();
            byte[] payload = rpc.Serialize();
            byte[] header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.RpcNtf, (uint)payload.Length).Serialize();
            byte[] frame = new byte[header.Length + payload.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(payload, 0, frame, header.Length, payload.Length);
            NetworkModule.Instance.Send(frame);
            return true;
        }

        private void _OnKcpSessionRegistered()
        {
            if (!_IsInitialized || _State != AuthState.KcpConnecting || _CurrentAccountInfo == null)
            {
                return;
            }

            var requestId = _PendingRequestId;
            _SetState(AuthState.HandShaking);
            if (!_IsCurrentRequest(requestId) || _State != AuthState.HandShaking)
            {
                return;
            }

            byte[] handShakeFrame = _BuildClientHandShakeFrame(_CurrentAccountInfo.SessionId, _AdmissionToken);
            DELogger.Info(
                LogTag,
                "KCP connected, sending handshake, account=" + _CurrentAccountInfo.Account + ", gate=" + _CurrentAccountInfo.ServerId + ", sessionId=" + _CurrentAccountInfo.SessionId + ".");
            NetworkModule.Instance.Send(handShakeFrame);
        }

        private void _OnKcpReceive(byte[] data)
        {
            if (!_IsInitialized || data == null || data.Length == 0)
            {
                return;
            }

            _ReceiveBuffer.AddRange(data);
            _TryHandleReceivedFrames(_PendingRequestId);
        }

        private void _OnKcpSessionDisconnected()
        {
            if (!_IsInitialized)
            {
                return;
            }

            if (_State == AuthState.Authenticated || _State == AuthState.LoggingOut)
            {
                DELogger.Warn(LogTag, "KCP session disconnected after auth success.");
                _RequestReturnToLogin(false, "Connection lost; server logout completion is unconfirmed.");
                return;
            }
            else if (_State != AuthState.Idle)
            {
                DELogger.Warn(LogTag, "KCP session disconnected before auth flow completed.");
            }

            _PendingRequestId = Guid.Empty;
            _ReceiveBuffer.Clear();
            _AdmissionToken = null;
            _PendingAccount = string.Empty;
            _RequestReturnToLogin(false, "Connection lost during login.");
        }

        private void _TryHandleReceivedFrames(Guid requestId)
        {
            while (_ReceiveBuffer.Count >= MessageDef.Header.WireSize)
            {
                _ReceiveBuffer.CopyTo(0, _ReceiveHeaderBuffer, 0, _ReceiveHeaderBuffer.Length);
                MessageDef.Header header;
                if (!MessageDef.Header.TryDeserialize(_ReceiveHeaderBuffer, 0, _ReceiveHeaderBuffer.Length, out header))
                {
                    _FailAuth("Received invalid client frame header during auth handshake.");
                    return;
                }

                ulong wireFrameLength = (ulong)header.HeaderLength + header.Length;
                if (wireFrameLength > int.MaxValue)
                {
                    _FailAuth("Received client frame exceeds the supported buffer length.");
                    return;
                }
                var frameLength = (int)wireFrameLength;
                if (_ReceiveBuffer.Count < frameLength)
                {
                    return;
                }

                byte[] payload = Array.Empty<byte>();
                if (header.Length > 0)
                {
                    payload = new byte[(int)header.Length];
                    _ReceiveBuffer.CopyTo(header.HeaderLength, payload, 0, payload.Length);
                }

                _ReceiveBuffer.RemoveRange(0, frameLength);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                NetworkModule.Instance.RecordReceivedFrame(frameLength);
#endif
                _HandleReceivedFrame(header, payload);
                if (!_IsCurrentRequest(requestId) || _State == AuthState.Idle)
                {
                    return;
                }
            }
        }

        private void _HandleReceivedFrame(MessageDef.Header header, byte[] payload)
        {
            if (_CurrentAccountInfo == null)
            {
                return;
            }

            if (!MessageDef.MessageID.IsCS(header.MessageId))
            {
                DELogger.Warn(LogTag, "Received non-CS message, messageId=" + header.MessageId + ".");
                return;
            }

            if (header.MessageId == (uint)MessageDef.MessageID.CS.LogoutRsp)
            {
                _HandleLogoutRsp(payload);
                return;
            }
            if (_State == AuthState.LoggingOut || _ReturningToLogin)
            {
                return;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (header.MessageId == (uint)MessageDef.MessageID.CS.NetworkStatsRsp)
            {
                NetworkModule.Instance.ReceiveStatistics(payload);
                return;
            }
#endif
            if (header.MessageId == (uint)MessageDef.MessageID.CS.HandShakeRsp)
            {
                _HandleHandShakeRsp(payload);
                return;
            }

            if (header.MessageId == (uint)MessageDef.MessageID.CS.LoginRsp)
            {
                _HandleLoginRsp(payload);
                return;
            }

            if (header.MessageId == (uint)MessageDef.MessageID.CS.RpcNtf)
            {
                _HandleRpcNtf(payload);
                return;
            }

            if (header.MessageId == (uint)MessageDef.MessageID.CS.AvatarMovementNtf
                || header.MessageId == (uint)MessageDef.MessageID.CS.AvatarMovementCorrectionNtf)
            {
                _HandleAvatarMovement(header.MessageId, payload);
                return;
            }

            DELogger.Warn(
                LogTag,
                "Ignore unexpected message during auth flow, messageId=" + header.MessageId + ", state=" + _State + ".");
        }

        private void _HandleRpcNtf(byte[] payload)
        {
            MessageDef.AvatarRpc rpc;
            if (!MessageDef.AvatarRpc.TryDeserialize(payload, 0, payload == null ? 0 : payload.Length, out rpc))
            {
                DELogger.Warn(LogTag, "Received invalid avatar RPC payload.");
                return;
            }

            if (_State != AuthState.Authenticated || _CurrentAccountInfo?.Avatar == null)
            {
                DELogger.Error(LogTag, "Received Avatar RPC before LoginRsp created the client Avatar.");
                return;
            }
            if (rpc.AvatarId != _CurrentAccountInfo.AvatarId)
            {
                DELogger.Warn(LogTag, "Ignore avatar RPC because avatar id mismatched, expected=" + _CurrentAccountInfo.AvatarId + ", actual=" + rpc.AvatarId + ".");
                return;
            }

            if (!_InvokeGeneratedClientRpc(_CurrentAccountInfo.Avatar, rpc.MethodId, rpc.ArgsPayload))
            {
                DELogger.Warn(LogTag, "Failed to apply avatar RPC, avatarId=" + rpc.AvatarId + ", methodId=" + rpc.MethodId + ".");
                return;
            }

            _NotifyAvatarUpdated(_CurrentAccountInfo);
        }

        private void _HandleHandShakeRsp(byte[] payload)
        {
            if (_State != AuthState.HandShaking)
            {
                DELogger.Warn(
                    LogTag,
                    "Ignore handshake response because auth system is not in handshaking state, state=" + _State + ".");
                return;
            }

            MessageDef.ClientHandShakeMessage handShakeMessage;
            if (!MessageDef.ClientHandShakeMessage.TryDeserialize(payload, 0, payload.Length, out handShakeMessage))
            {
                _FailAuth("Received invalid handshake response payload.");
                return;
            }

            if (handShakeMessage.SessionId != _CurrentAccountInfo.SessionId)
            {
                _FailAuth(
                    "Received handshake response with mismatched sessionId, expected="
                    + _CurrentAccountInfo.SessionId
                    + ", actual="
                    + handShakeMessage.SessionId
                    + ".");
                return;
            }

            var requestId = _PendingRequestId;
            _AdmissionToken = null;
            _SetState(AuthState.LoggingIn);
            if (!_IsCurrentRequest(requestId) || _State != AuthState.LoggingIn)
            {
                return;
            }
            DELogger.Info(
                LogTag,
                "Auth handshake succeeded, sending LoginReq, account=" + _CurrentAccountInfo.Account + ", gate=" + _CurrentAccountInfo.ServerId + ", sessionId=" + _CurrentAccountInfo.SessionId + ", conv=" + _CurrentAccountInfo.Conv + ".");
            NetworkModule.Instance.Send(_BuildLoginReqFrame());
        }

        private void _HandleLoginRsp(byte[] payload)
        {
            if (_State != AuthState.LoggingIn && _State != AuthState.Authenticated)
            {
                DELogger.Warn(LogTag, "Ignore login response because auth system is not logging in, state=" + _State + ".");
                return;
            }

            MessageDef.LoginRsp loginRsp;
            if (!MessageDef.LoginRsp.TryDeserialize(payload, 0, payload.Length, out loginRsp))
            {
                _FailAuth("Received invalid login response payload.");
                return;
            }

            if (!loginRsp.IsSuccess)
            {
                _FailAuth("Login failed, statusCode=" + loginRsp.StatusCode + ", error=" + loginRsp.Error + ".");
                return;
            }

            var accountInfo = _CurrentAccountInfo;
            // 失败响应仍在上方处理顶号；同会话成功响应不能替换已经创建或正在创建的本人。
            if (_State == AuthState.Authenticated || ReferenceEquals(_CreatingAvatarAccountInfo, accountInfo))
            {
                return;
            }

            if (loginRsp.AvatarId == Guid.Empty)
            {
                _FailAuth("Login failed because avatar id is empty.");
                return;
            }

            if (loginRsp.AvatarData == null || loginRsp.AvatarData.Length == 0)
            {
                _FailAuth("Login failed because avatar data is empty.");
                return;
            }

            ClientPlayerAvatar avatar;
            var game = GameInstance.Instance;
            _CreatingAvatarAccountInfo = accountInfo;
            try
            {
                avatar = ClientEntityFactory.CreatePlayerAvatar(loginRsp.AvatarData, loginRsp.AvatarId);
            }
            finally
            {
                if (ReferenceEquals(_CreatingAvatarAccountInfo, accountInfo))
                {
                    _CreatingAvatarAccountInfo = null;
                }
            }

            if (avatar == null)
            {
                if (_IsLoginResponseCurrent(accountInfo, game))
                {
                    _FailAuth("Login failed because avatar initialization failed.");
                }
                return;
            }
            if (!_IsLoginResponseCurrent(accountInfo, game))
            {
                avatar.UnInitializeEntity();
                return;
            }

            if (avatar.Guid != loginRsp.AvatarId)
            {
                avatar.UnInitializeEntity();
                if (_IsLoginResponseCurrent(accountInfo, game))
                {
                    _FailAuth("Login failed because avatar data id mismatched, expected=" + loginRsp.AvatarId + ", actual=" + avatar.Guid + ".");
                }
                return;
            }

            avatar.BindClientSession(accountInfo.SessionId);
            accountInfo.AvatarId = loginRsp.AvatarId;
            game.SetPlayerAvatar(avatar);
            if (!_IsLoginResponseCurrent(accountInfo, game) || !ReferenceEquals(game.PlayerAvatar, avatar))
            {
                avatar.UnInitializeEntity();
                return;
            }
            _SetState(AuthState.Authenticated);
            if (!_IsInitialized || _State != AuthState.Authenticated || !ReferenceEquals(_CurrentAccountInfo, accountInfo)
                || !ReferenceEquals(GameInstance.Instance, game) || !ReferenceEquals(game.PlayerAvatar, avatar))
            {
                return;
            }
            DELogger.Info(
                LogTag,
                "Login succeeded, account=" + accountInfo.Account + ", gate=" + accountInfo.ServerId + ", sessionId=" + accountInfo.SessionId
                + ", conv=" + accountInfo.Conv + ", avatarId=" + accountInfo.AvatarId + ".");
            _NotifyLoginSucceeded(accountInfo);
        }

        private bool _IsLoginResponseCurrent(AuthAccountInfo accountInfo, GameInstance game)
        {
            return _IsInitialized && _State == AuthState.LoggingIn && ReferenceEquals(_CurrentAccountInfo, accountInfo)
                && game != null && ReferenceEquals(GameInstance.Instance, game);
        }

        private bool _InvokeGeneratedClientRpc(ClientAvatar avatar, uint methodId, byte[] argsPayload)
        {
            if (_InvokeGeneratedClientRpcOnTarget(avatar, methodId, argsPayload))
            {
                return true;
            }

            foreach (ClientEntityComponent component in avatar.Components)
            {
                if (_InvokeGeneratedClientRpcOnTarget(component, methodId, argsPayload))
                {
                    return true;
                }
            }

            return false;
        }

        private bool _InvokeGeneratedClientRpcOnTarget(object target, uint methodId, byte[] argsPayload)
        {
            for (var currentType = target.GetType(); currentType != null; currentType = currentType.BaseType)
            {
                var methodInfo = currentType.GetMethod(
                    "__DEGF_RPC_InvokeClientRpc",
                    System.Reflection.BindingFlags.Static
                    | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.NonPublic
                    | System.Reflection.BindingFlags.DeclaredOnly
                );
                if (methodInfo == null)
                {
                    continue;
                }

                if ((bool)methodInfo.Invoke(null, new object[] { target, methodId, new RpcBinaryReader(argsPayload) }))
                {
                    return true;
                }
            }

            return false;
        }

        private byte[] _BuildClientHandShakeFrame(ulong sessionId, byte[] admissionToken)
        {
            MessageDef.ClientHandShakeRequest handShakeMessage = new MessageDef.ClientHandShakeRequest();
            handShakeMessage.Version = MessageDef.ClientHandShakeRequest.CurrentVersion;
            handShakeMessage.Reserved = 0;
            handShakeMessage.SessionId = sessionId;
            handShakeMessage.AdmissionToken = admissionToken;

            byte[] payload = handShakeMessage.Serialize();
            byte[] header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.HandShakeReq, (uint)payload.Length).Serialize();
            byte[] frame = new byte[header.Length + payload.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(payload, 0, frame, header.Length, payload.Length);
            return frame;
        }

        private byte[] _BuildLoginReqFrame()
        {
            MessageDef.LoginReq loginReq = new MessageDef.LoginReq();
            loginReq.Version = MessageDef.LoginReq.CurrentVersion;
            loginReq.Reserved = 0;

            byte[] payload = loginReq.Serialize();
            byte[] header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.LoginReq, (uint)payload.Length).Serialize();
            byte[] frame = new byte[header.Length + payload.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(payload, 0, frame, header.Length, payload.Length);
            return frame;
        }

        private static bool _TryParseAdmissionToken(string value, out byte[] token)
        {
            token = null;
            if (value == null || value.Length != MessageDef.ClientHandShakeRequest.TokenSize * 2)
            {
                return false;
            }

            var parsed = new byte[MessageDef.ClientHandShakeRequest.TokenSize];
            for (int index = 0; index < parsed.Length; index++)
            {
                if (!byte.TryParse(value.Substring(index * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out parsed[index]))
                {
                    return false;
                }
            }

            token = parsed;
            return true;
        }

        private void _FailAuth(string message)
        {
            DELogger.Error(LogTag, message);
            var failedCallback = _PendingFailedCallback;
            _RequestReturnToLogin(false, message);
            _NotifyLoginFailed(failedCallback, message);
        }

        private void _SetState(AuthState state)
        {
            if (_State == state)
            {
                return;
            }

            _State = state;
            if (IsLoggingIn)
            {
                _LoginDeadline = Time.realtimeSinceStartup + LoginStageTimeoutSeconds;
            }
            var callback = _PendingStateChangedCallback;
            if (callback == null)
            {
                return;
            }

            try
            {
                callback(state);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void _NotifyLoginSucceeded(AuthAccountInfo accountInfo)
        {
            var callback = _PendingSucceededCallback;
            _ClearLoginCallbacks();
            if (callback == null)
            {
                return;
            }

            try
            {
                callback(accountInfo);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void _NotifyAvatarUpdated(AuthAccountInfo accountInfo)
        {
            var callback = AvatarUpdated;
            if (callback == null)
            {
                return;
            }

            try
            {
                callback(accountInfo);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void _NotifyLoginFailed(Action<string> callback, string message)
        {
            if (callback == null)
            {
                return;
            }

            try
            {
                callback(message);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }

        private void _NotifyLoginFailedImmediately(Action<string> callback, string message)
        {
            DELogger.Error(LogTag, message);
            _NotifyLoginFailed(callback, message);
        }

        private void _ClearLoginCallbacks()
        {
            _PendingStateChangedCallback = null;
            _PendingSucceededCallback = null;
            _PendingFailedCallback = null;
        }

        private bool _IsInitialized;
        private AuthState _State = AuthState.Idle;
        private float _LoginDeadline;
        private string _PendingAccount = string.Empty;
        private Guid _PendingRequestId;
        private byte[] _AdmissionToken;
        private AuthAccountInfo _CurrentAccountInfo;
        private AuthAccountInfo _CreatingAvatarAccountInfo;
        private Action<AuthState> _PendingStateChangedCallback;
        private Action<AuthAccountInfo> _PendingSucceededCallback;
        private Action<string> _PendingFailedCallback;
        private readonly List<byte> _ReceiveBuffer = new List<byte>();
        private readonly byte[] _ReceiveHeaderBuffer = new byte[MessageDef.Header.WireSize];
    }
}
namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>主动退出或连接结束后的返回登录结果；Confirmed 只在收到服务器保存成功响应时成立。</summary>
    public sealed class LogoutResult
    {
        public Guid LogoutId { get; }
        public uint StatusCode { get; }
        public bool Confirmed { get; }
        public string Reason { get; }

        internal LogoutResult(Guid logoutId, uint statusCode, bool confirmed, string reason)
        {
            LogoutId = logoutId;
            StatusCode = statusCode;
            Confirmed = confirmed;
            Reason = reason;
        }
    }

    public partial class AuthModule
    {
        private const float LogoutTimeoutSeconds = 30f;
        private Guid _LogoutId;
        private float _LogoutDeadline;
        private bool _ReturningToLogin;

        public LogoutResult LastLogoutResult { get; private set; }
        public event Action<LogoutResult> LogoutUpdated;
        internal event Action ReturnToLoginRequested;

        /// <summary>首次退出生成操作标识；等待或保存失败时重试始终复用同一标识。</summary>
        public bool Logout()
        {
            if (!_IsInitialized || _ReturningToLogin || (_State != AuthState.Authenticated && _State != AuthState.LoggingOut))
            {
                return false;
            }
            if (_LogoutId == Guid.Empty)
            {
                _LogoutId = Guid.NewGuid();
            }
            _SetState(AuthState.LoggingOut);
            if (NetworkModule.Instance?.IsConnected != true)
            {
                _RequestReturnToLogin(false, "Connection lost; server logout completion is unconfirmed.");
                return false;
            }
            _LogoutDeadline = Time.realtimeSinceStartup + LogoutTimeoutSeconds;
            var request = new MessageDef.LogoutReq
            {
                Version = MessageDef.LogoutReq.CurrentVersion,
                Reserved = 0,
                LogoutId = _LogoutId,
            };
            byte[] payload = request.Serialize();
            byte[] header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.LogoutReq, (uint)payload.Length).Serialize();
            var frame = new byte[header.Length + payload.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(payload, 0, frame, header.Length, payload.Length);
            NetworkModule.Instance.Send(frame);
            _PublishLogoutResult(202, false, "Saving character and logging out...");
            return true;
        }

        /// <summary>收包后检查登录阶段和退出超时，再通知应用返回登录界面。</summary>
        public void Tick()
        {
            // Gate 回收超时会话后，KCP 客户端不一定能收到断开通知。
            if (IsLoggingIn && Time.realtimeSinceStartup >= _LoginDeadline)
            {
                _FailAuth($"Login timed out ({_State}). Please try again.");
            }
            if (_State == AuthState.LoggingOut && !_ReturningToLogin && Time.realtimeSinceStartup >= _LogoutDeadline)
            {
                _RequestReturnToLogin(false, "Logout timed out; server completion is unconfirmed.");
            }
            if (_ReturningToLogin)
            {
                ReturnToLoginRequested?.Invoke();
            }
        }

        private void _HandleLogoutRsp(byte[] payload)
        {
            if (_State != AuthState.LoggingOut || _ReturningToLogin
                || !MessageDef.LogoutRsp.TryDeserialize(payload, 0, payload.Length, out var response)
                || response.LogoutId != _LogoutId)
            {
                return;
            }
            if (response.StatusCode == 200)
            {
                _RequestReturnToLogin(true, "Character saved. Logged out.");
            }
            else if (response.StatusCode == 503)
            {
                _PublishLogoutResult(503, false, "Character save failed. Retry logout to save the same character snapshot.");
            }
            else if (response.StatusCode == 409)
            {
                _RequestReturnToLogin(false, "This session is no longer current; logout completion is unconfirmed.", 409);
            }
            else if (response.StatusCode == 202)
            {
                _PublishLogoutResult(202, false, "Server is still completing logout...");
            }
        }

        private void _PublishLogoutResult(uint statusCode, bool confirmed, string reason)
        {
            LastLogoutResult = new LogoutResult(_LogoutId, statusCode, confirmed, reason);
            DELogger.Info(LogTag, reason);
            LogoutUpdated?.Invoke(LastLogoutResult);
        }

        private void _RequestReturnToLogin(bool confirmed, string reason, uint statusCode = 0)
        {
            if (_ReturningToLogin)
            {
                return;
            }
            _ReturningToLogin = true;
            _PendingRequestId = Guid.Empty;
            _ReceiveBuffer.Clear();
            _AdmissionToken = null;
            _PendingAccount = string.Empty;
            _ClearLoginCallbacks();
            _SetState(AuthState.LoggingOut);
            // 由业务状态保留返回登录责任，Tick 在网络回调退栈后通知应用执行清理。
            _PublishLogoutResult(confirmed ? 200u : statusCode, confirmed, reason);
        }

        internal void CompleteReturnToLogin()
        {
            NetworkModule.Instance?.Disconnect();
            _CurrentAccountInfo = null;
            _CreatingAvatarAccountInfo = null;
            _LogoutId = Guid.Empty;
            _LogoutDeadline = 0;
            _ReturningToLogin = false;
            _SetState(AuthState.Idle);
        }
    }
}
