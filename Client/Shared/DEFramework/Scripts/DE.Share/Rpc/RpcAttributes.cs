using System;

namespace DE.Share.Rpc
{
    public static class RpcMethodId
    {
        public static uint Compute(string methodName, params object[] args)
        {
            return ComputeByParameterTypeNames(methodName, GetParameterTypeNames(args));
        }

        public static uint ComputeByParameterTypeNames(string methodName, params string[] parameterTypeNames)
        {
            if (string.IsNullOrEmpty(methodName))
            {
                throw new ArgumentException("RPC method name cannot be empty.", nameof(methodName));
            }

            string signature = methodName + "(" + string.Join(",", parameterTypeNames ?? Array.Empty<string>()) + ")";
            const uint offsetBasis = 2166136261u;
            const uint prime = 16777619u;
            uint hash = offsetBasis;
            foreach (char character in signature)
            {
                hash ^= character;
                hash *= prime;
            }

            return hash == 0 ? 1u : hash;
        }

        private static string[] GetParameterTypeNames(object[] args)
        {
            if (args == null || args.Length == 0)
            {
                return Array.Empty<string>();
            }

            string[] typeNames = new string[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                object arg = args[i];
                if (arg is Guid)
                {
                    typeNames[i] = "System.Guid";
                    continue;
                }
                if (arg is byte[])
                {
                    typeNames[i] = "byte[]";
                    continue;
                }
                if (arg is string[])
                {
                    typeNames[i] = "string[]";
                    continue;
                }
                if (arg is byte[][])
                {
                    typeNames[i] = "byte[][]";
                    continue;
                }
                if (arg == null || arg is string)
                {
                    typeNames[i] = "string";
                    continue;
                }

                if (arg is int)
                {
                    typeNames[i] = "int";
                    continue;
                }

                if (arg is ulong)
                {
                    typeNames[i] = "ulong";
                    continue;
                }

                Type argType = arg.GetType();
                if (argType.IsEnum)
                {
                    typeNames[i] = argType.FullName ?? argType.Name;
                    continue;
                }

                if (arg is EntityProxy)
                {
                    typeNames[i] = "DE.Share.Rpc.EntityProxy";
                    continue;
                }

                if (arg is EntityMailBox)
                {
                    typeNames[i] = "DE.Share.Rpc.EntityMailBox";
                    continue;
                }

                throw new NotSupportedException("Unsupported RPC argument type: " + arg.GetType().FullName);
            }

            return typeNames;
        }
    }

    /// <summary>客户端实体和组件的接收入口。生成的重写只在命中方法后读取参数。</summary>
    public abstract class ClientRpcTarget
    {
        public virtual bool InvokeClientRpc(uint methodId, RpcBinaryReader reader) => false;
    }

    /// <summary>服务端实体和组件的接收入口。未命中时保留读取位置，供后续组件分发。</summary>
    public abstract class ServerRpcTarget
    {
        public virtual bool InvokeServerRpc(uint methodId, RpcBinaryReader reader) => false;
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
    public sealed class ServerRpcAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
    public sealed class ClientRpcAttribute : Attribute
    {
    }
}
