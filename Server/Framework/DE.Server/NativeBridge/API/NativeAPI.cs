using System;
using System.Runtime.InteropServices;
using Assets.Scripts.DE.Share;

namespace DE.Server.NativeBridge
{
    /// <summary>
    /// Native API called from managed code
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct NativeApiTable
    {
        public IntPtr Context;
        public IntPtr Log;
        public IntPtr NotifyGameServerReady;
        public IntPtr SendCreateAvatarReq;
        public IntPtr SendCreateAvatarRsp;
        public IntPtr SendAvatarLoginRsp;
        public IntPtr ActiveDisconnectClient;
        public IntPtr SendAvatarRpcToServer;
        public IntPtr SendAvatarRpcToClient;
        public IntPtr SendServerRpcToServer;
        public IntPtr AddTimer;
        public IntPtr CancelTimer;
        public IntPtr PostToIoContext;
        public IntPtr CompleteLoginAuthValidation;
        public IntPtr SendSystemCommandToServer;
        public IntPtr SendAvatarMovementToServer;
        public IntPtr SendAvatarMovementToClient;
    }



    public static class NativeAPI
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void NativeNotifyGameServerReadyDelegate(IntPtr context);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendCreateAvatarReqDelegate(
            IntPtr context,
            IntPtr targetServerId,
            IntPtr avatarId,
            ulong clientSessionId
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendCreateAvatarRspDelegate(
            IntPtr context,
            IntPtr targetServerId,
            IntPtr avatarId,
            ulong clientSessionId,
            int isSuccess,
            int statusCode,
            IntPtr error,
            IntPtr avatarData,
            int avatarDataSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendAvatarLoginRspDelegate(
            IntPtr context,
            ulong clientSessionId,
            IntPtr avatarId,
            int isSuccess,
            int statusCode,
            IntPtr error,
            IntPtr avatarData,
            int avatarDataSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeActiveDisconnectClientDelegate(IntPtr context, ulong clientSessionId);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendAvatarRpcToServerDelegate(
            IntPtr context,
            IntPtr targetServerId,
            IntPtr payload,
            int payloadSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendAvatarMovementToServerDelegate(
            IntPtr context,
            IntPtr targetServerId,
            IntPtr payload,
            int payloadSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendAvatarRpcToClientDelegate(
            IntPtr context,
            ulong clientSessionId,
            IntPtr payload,
            int payloadSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendAvatarMovementToClientDelegate(
            IntPtr context,
            ulong clientSessionId,
            uint messageId,
            IntPtr payload,
            int payloadSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendServerRpcToServerDelegate(
            IntPtr context,
            IntPtr targetServerId,
            IntPtr payload,
            int payloadSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeSendSystemCommandToServerDelegate(
            IntPtr context,
            IntPtr targetServerId,
            IntPtr payload,
            int payloadSizeBytes
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate ulong NativeAddTimerDelegate(
            IntPtr context,
            long delayMilliseconds,
            int repeat,
            IntPtr callback,
            IntPtr state
        );

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeCancelTimerDelegate(IntPtr context, ulong timerId);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void ManagedPostCallbackDelegate(IntPtr context, IntPtr state);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativePostToIoContextDelegate(IntPtr context, IntPtr callback, IntPtr state);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int NativeCompleteLoginAuthValidationDelegate(
            IntPtr context,
            ulong requestId,
            IntPtr payload,
            int payloadSizeBytes
        );

        private static IntPtr s_context;
        private static NativeNotifyGameServerReadyDelegate s_notifyGameServerReady;
        private static NativeSendCreateAvatarReqDelegate s_sendCreateAvatarReq;
        private static NativeSendCreateAvatarRspDelegate s_sendCreateAvatarRsp;
        private static NativeSendAvatarLoginRspDelegate s_sendAvatarLoginRsp;
        private static NativeActiveDisconnectClientDelegate s_activeDisconnectClient;
        private static NativeSendAvatarRpcToServerDelegate s_sendAvatarRpcToServer;
        private static NativeSendAvatarMovementToServerDelegate s_sendAvatarMovementToServer;
        private static NativeSendAvatarRpcToClientDelegate s_sendAvatarRpcToClient;
        private static NativeSendAvatarMovementToClientDelegate s_sendAvatarMovementToClient;
        private static NativeSendServerRpcToServerDelegate s_sendServerRpcToServer;
        private static NativeSendSystemCommandToServerDelegate s_sendSystemCommandToServer;
        private static NativeAddTimerDelegate s_addTimer;
        private static NativeCancelTimerDelegate s_cancelTimer;
        private static NativePostToIoContextDelegate s_postToIoContext;
        private static NativeCompleteLoginAuthValidationDelegate s_completeLoginAuthValidation;

        public static void Initialize(NativeApiTable nativeApi)
        {
            DETimer.Reset();
            s_context = nativeApi.Context;
            DELogger.Initialize(nativeApi.Context, nativeApi.Log);

            if (nativeApi.NotifyGameServerReady == IntPtr.Zero)
            {
                s_notifyGameServerReady = null;
            }
            else
            {
                s_notifyGameServerReady = Marshal.GetDelegateForFunctionPointer<NativeNotifyGameServerReadyDelegate>(
                    nativeApi.NotifyGameServerReady
                );
            }

            if (nativeApi.AddTimer == IntPtr.Zero)
            {
                s_addTimer = null;
            }
            else
            {
                s_addTimer = Marshal.GetDelegateForFunctionPointer<NativeAddTimerDelegate>(nativeApi.AddTimer);
            }

            if (nativeApi.CancelTimer == IntPtr.Zero)
            {
                s_cancelTimer = null;
            }
            else
            {
                s_cancelTimer = Marshal.GetDelegateForFunctionPointer<NativeCancelTimerDelegate>(nativeApi.CancelTimer);
            }

            if (nativeApi.SendCreateAvatarReq == IntPtr.Zero)
            {
                s_sendCreateAvatarReq = null;
            }
            else
            {
                s_sendCreateAvatarReq = Marshal.GetDelegateForFunctionPointer<NativeSendCreateAvatarReqDelegate>(
                    nativeApi.SendCreateAvatarReq
                );
            }

            if (nativeApi.SendCreateAvatarRsp == IntPtr.Zero)
            {
                s_sendCreateAvatarRsp = null;
            }
            else
            {
                s_sendCreateAvatarRsp = Marshal.GetDelegateForFunctionPointer<NativeSendCreateAvatarRspDelegate>(
                    nativeApi.SendCreateAvatarRsp
                );
            }

            if (nativeApi.SendAvatarLoginRsp == IntPtr.Zero)
            {
                s_sendAvatarLoginRsp = null;
            }
            else
            {
                s_sendAvatarLoginRsp = Marshal.GetDelegateForFunctionPointer<NativeSendAvatarLoginRspDelegate>(
                    nativeApi.SendAvatarLoginRsp
                );
            }

            if (nativeApi.ActiveDisconnectClient == IntPtr.Zero)
            {
                s_activeDisconnectClient = null;
            }
            else
            {
                s_activeDisconnectClient = Marshal.GetDelegateForFunctionPointer<NativeActiveDisconnectClientDelegate>(
                    nativeApi.ActiveDisconnectClient
                );
            }

            if (nativeApi.SendAvatarRpcToServer == IntPtr.Zero)
            {
                s_sendAvatarRpcToServer = null;
            }
            else
            {
                s_sendAvatarRpcToServer = Marshal.GetDelegateForFunctionPointer<NativeSendAvatarRpcToServerDelegate>(
                    nativeApi.SendAvatarRpcToServer
                );
            }

            if (nativeApi.SendAvatarMovementToServer == IntPtr.Zero)
            {
                s_sendAvatarMovementToServer = null;
            }
            else
            {
                s_sendAvatarMovementToServer = Marshal.GetDelegateForFunctionPointer<NativeSendAvatarMovementToServerDelegate>(
                    nativeApi.SendAvatarMovementToServer
                );
            }

            if (nativeApi.SendAvatarRpcToClient == IntPtr.Zero)
            {
                s_sendAvatarRpcToClient = null;
            }
            else
            {
                s_sendAvatarRpcToClient = Marshal.GetDelegateForFunctionPointer<NativeSendAvatarRpcToClientDelegate>(
                    nativeApi.SendAvatarRpcToClient
                );
            }

            if (nativeApi.SendAvatarMovementToClient == IntPtr.Zero)
            {
                s_sendAvatarMovementToClient = null;
            }
            else
            {
                s_sendAvatarMovementToClient = Marshal.GetDelegateForFunctionPointer<NativeSendAvatarMovementToClientDelegate>(
                    nativeApi.SendAvatarMovementToClient
                );
            }

            if (nativeApi.SendServerRpcToServer == IntPtr.Zero)
            {
                s_sendServerRpcToServer = null;
            }
            else
            {
                s_sendServerRpcToServer = Marshal.GetDelegateForFunctionPointer<NativeSendServerRpcToServerDelegate>(
                    nativeApi.SendServerRpcToServer
                );
            }

            if (nativeApi.SendSystemCommandToServer == IntPtr.Zero)
            {
                s_sendSystemCommandToServer = null;
            }
            else
            {
                s_sendSystemCommandToServer = Marshal.GetDelegateForFunctionPointer<NativeSendSystemCommandToServerDelegate>(
                    nativeApi.SendSystemCommandToServer
                );
            }

            if (nativeApi.PostToIoContext == IntPtr.Zero)
            {
                s_postToIoContext = null;
            }
            else
            {
                s_postToIoContext = Marshal.GetDelegateForFunctionPointer<NativePostToIoContextDelegate>(
                    nativeApi.PostToIoContext
                );
            }

            if (nativeApi.CompleteLoginAuthValidation == IntPtr.Zero)
            {
                s_completeLoginAuthValidation = null;
            }
            else
            {
                s_completeLoginAuthValidation = Marshal.GetDelegateForFunctionPointer<NativeCompleteLoginAuthValidationDelegate>(
                    nativeApi.CompleteLoginAuthValidation
                );
            }
        }

        public static void Reset()
        {
            DETimer.Reset();
            s_context = IntPtr.Zero;
            s_notifyGameServerReady = null;
            s_sendCreateAvatarReq = null;
            s_sendCreateAvatarRsp = null;
            s_sendAvatarLoginRsp = null;
            s_activeDisconnectClient = null;
            s_sendAvatarRpcToServer = null;
            s_sendAvatarMovementToServer = null;
            s_sendAvatarRpcToClient = null;
            s_sendAvatarMovementToClient = null;
            s_sendServerRpcToServer = null;
            s_sendSystemCommandToServer = null;
            s_addTimer = null;
            s_cancelTimer = null;
            s_postToIoContext = null;
            s_completeLoginAuthValidation = null;
            DELogger.Reset();
        }

        public static void NotifyGameServerReady()
        {
            if (s_notifyGameServerReady == null)
            {
                return;
            }

            s_notifyGameServerReady(s_context);
        }

        public static bool SendCreateAvatarReq(string targetServerId, Guid avatarId, ulong clientSessionId = 0)
        {
            if (s_sendCreateAvatarReq == null || string.IsNullOrWhiteSpace(targetServerId))
            {
                return false;
            }

            IntPtr targetServerIdPtr = IntPtr.Zero;
            IntPtr avatarIdPtr = IntPtr.Zero;
            try
            {
                targetServerIdPtr = Marshal.StringToCoTaskMemUTF8(targetServerId);
                avatarIdPtr = CopyGuidToNative(avatarId);
                return s_sendCreateAvatarReq(s_context, targetServerIdPtr, avatarIdPtr, clientSessionId) != 0;
            }
            finally
            {
                FreeNative(targetServerIdPtr);
                FreeNative(avatarIdPtr);
            }
        }

        public static bool SendCreateAvatarRsp(string targetServerId, Guid avatarId, ulong clientSessionId, bool isSuccess, int statusCode, string error, byte[] avatarData)
        {
            if (s_sendCreateAvatarRsp == null || string.IsNullOrWhiteSpace(targetServerId))
            {
                return false;
            }

            IntPtr targetServerIdPtr = IntPtr.Zero;
            IntPtr avatarIdPtr = IntPtr.Zero;
            IntPtr errorPtr = IntPtr.Zero;
            IntPtr avatarDataPtr = IntPtr.Zero;
            try
            {
                targetServerIdPtr = Marshal.StringToCoTaskMemUTF8(targetServerId);
                avatarIdPtr = CopyGuidToNative(avatarId);
                errorPtr = Marshal.StringToCoTaskMemUTF8(error ?? string.Empty);
                avatarDataPtr = CopyPayloadToNative(avatarData);
                return s_sendCreateAvatarRsp(
                    s_context,
                    targetServerIdPtr,
                    avatarIdPtr,
                    clientSessionId,
                    isSuccess ? 1 : 0,
                    statusCode,
                    errorPtr,
                    avatarDataPtr,
                    avatarData == null ? 0 : avatarData.Length
                ) != 0;
            }
            finally
            {
                FreeNative(targetServerIdPtr);
                FreeNative(avatarIdPtr);
                FreeNative(errorPtr);
                FreeNative(avatarDataPtr);
            }
        }

        public static bool SendAvatarLoginRsp(ulong clientSessionId, Guid avatarId, bool isSuccess, int statusCode, string error, byte[] avatarData)
        {
            if (s_sendAvatarLoginRsp == null)
            {
                return false;
            }

            IntPtr avatarIdPtr = IntPtr.Zero;
            IntPtr errorPtr = IntPtr.Zero;
            IntPtr avatarDataPtr = IntPtr.Zero;
            try
            {
                avatarIdPtr = CopyGuidToNative(avatarId);
                errorPtr = Marshal.StringToCoTaskMemUTF8(error ?? string.Empty);
                avatarDataPtr = CopyPayloadToNative(avatarData);
                return s_sendAvatarLoginRsp(
                    s_context,
                    clientSessionId,
                    avatarIdPtr,
                    isSuccess ? 1 : 0,
                    statusCode,
                    errorPtr,
                    avatarDataPtr,
                    avatarData == null ? 0 : avatarData.Length
                ) != 0;
            }
            finally
            {
                FreeNative(avatarIdPtr);
                FreeNative(errorPtr);
                FreeNative(avatarDataPtr);
            }
        }

        public static bool ActiveDisconnectClient(ulong clientSessionId)
        {
            if (s_activeDisconnectClient == null || clientSessionId == 0)
            {
                return false;
            }

            return s_activeDisconnectClient(s_context, clientSessionId) != 0;
        }

        public static bool SendAvatarRpcToServer(string targetServerId, byte[] payload)
        {
            if (s_sendAvatarRpcToServer == null || string.IsNullOrWhiteSpace(targetServerId))
            {
                return false;
            }

            IntPtr targetServerIdPtr = IntPtr.Zero;
            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                targetServerIdPtr = Marshal.StringToCoTaskMemUTF8(targetServerId);
                payloadPtr = CopyPayloadToNative(payload);
                return s_sendAvatarRpcToServer(
                    s_context,
                    targetServerIdPtr,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(targetServerIdPtr);
                FreeNative(payloadPtr);
            }
        }

        public static bool SendAvatarMovementToServer(string targetServerId, byte[] payload)
        {
            if (s_sendAvatarMovementToServer == null || string.IsNullOrWhiteSpace(targetServerId))
            {
                return false;
            }

            IntPtr targetServerIdPtr = IntPtr.Zero;
            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                targetServerIdPtr = Marshal.StringToCoTaskMemUTF8(targetServerId);
                payloadPtr = CopyPayloadToNative(payload);
                return s_sendAvatarMovementToServer(
                    s_context,
                    targetServerIdPtr,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(targetServerIdPtr);
                FreeNative(payloadPtr);
            }
        }

        public static bool SendAvatarRpcToClient(ulong clientSessionId, byte[] payload)
        {
            if (s_sendAvatarRpcToClient == null)
            {
                return false;
            }

            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                payloadPtr = CopyPayloadToNative(payload);
                return s_sendAvatarRpcToClient(
                    s_context,
                    clientSessionId,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(payloadPtr);
            }
        }

        public static bool SendAvatarMovementToClient(ulong clientSessionId, uint messageId, byte[] payload)
        {
            if (s_sendAvatarMovementToClient == null || clientSessionId == 0
                || (messageId != (uint)MessageDef.MessageID.CS.AvatarMovementNtf
                    && messageId != (uint)MessageDef.MessageID.CS.AvatarMovementCorrectionNtf
                    && messageId != (uint)MessageDef.MessageID.CS.LogoutRsp))
            {
                return false;
            }

            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                payloadPtr = CopyPayloadToNative(payload);
                return s_sendAvatarMovementToClient(
                    s_context,
                    clientSessionId,
                    messageId,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(payloadPtr);
            }
        }

        public static bool SendServerRpcToServer(string targetServerId, byte[] payload)
        {
            if (s_sendServerRpcToServer == null || string.IsNullOrWhiteSpace(targetServerId))
            {
                return false;
            }

            IntPtr targetServerIdPtr = IntPtr.Zero;
            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                targetServerIdPtr = Marshal.StringToCoTaskMemUTF8(targetServerId);
                payloadPtr = CopyPayloadToNative(payload);
                return s_sendServerRpcToServer(
                    s_context,
                    targetServerIdPtr,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(targetServerIdPtr);
                FreeNative(payloadPtr);
            }
        }

        public static bool SendSystemCommandToServer(string targetServerId, byte[] payload)
        {
            if (s_sendSystemCommandToServer == null || string.IsNullOrWhiteSpace(targetServerId))
            {
                return false;
            }

            IntPtr targetServerIdPtr = IntPtr.Zero;
            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                targetServerIdPtr = Marshal.StringToCoTaskMemUTF8(targetServerId);
                payloadPtr = CopyPayloadToNative(payload);
                return s_sendSystemCommandToServer(
                    s_context,
                    targetServerIdPtr,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(targetServerIdPtr);
                FreeNative(payloadPtr);
            }
        }

        private static IntPtr CopyGuidToNative(Guid guid)
        {
            var bytes = guid.ToByteArray();
            var ptr = Marshal.AllocCoTaskMem(bytes.Length);
            Marshal.Copy(bytes, 0, ptr, bytes.Length);
            return ptr;
        }

        private static IntPtr CopyPayloadToNative(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
            {
                return IntPtr.Zero;
            }

            var ptr = Marshal.AllocCoTaskMem(payload.Length);
            Marshal.Copy(payload, 0, ptr, payload.Length);
            return ptr;
        }

        private static void FreeNative(IntPtr ptr)
        {
            if (ptr != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(ptr);
            }
        }

        internal static ulong AddTimer(long delayMilliseconds, bool repeat, IntPtr callback, IntPtr state)
        {
            if (s_addTimer == null)
            {
                throw new InvalidOperationException("Native timer API is not available.");
            }

            return s_addTimer(s_context, delayMilliseconds, repeat ? 1 : 0, callback, state);
        }

        internal static bool CancelTimer(ulong timerId)
        {
            if (timerId == 0 || s_cancelTimer == null)
            {
                return false;
            }

            return s_cancelTimer(s_context, timerId) != 0;
        }

        internal static bool PostToIoContext(IntPtr callback, IntPtr state)
        {
            if (callback == IntPtr.Zero || s_postToIoContext == null)
            {
                return false;
            }

            return s_postToIoContext(s_context, callback, state) != 0;
        }

        public static bool CompleteLoginAuthValidation(ulong requestId, byte[] payload)
        {
            if (requestId == 0 || s_completeLoginAuthValidation == null)
            {
                return false;
            }

            IntPtr payloadPtr = IntPtr.Zero;
            try
            {
                payloadPtr = CopyPayloadToNative(payload);
                return s_completeLoginAuthValidation(
                    s_context,
                    requestId,
                    payloadPtr,
                    payload == null ? 0 : payload.Length
                ) != 0;
            }
            finally
            {
                FreeNative(payloadPtr);
            }
        }
    }
}
