using System;
using System.Collections.Generic;
using System.Reflection;
using ianco99.ToolBox.Services;
using NetBanana.Messages.ArchitecturalTypes;
using NetBanana.Messages.FundamentalTypes;
using NetBanana.Packets;
using NetBanana.RPC;

namespace NetBanana.Sync
{
    internal sealed class NetMethodsCache : IService
    {
        private PrimitiveMessageRegistry PrimitiveMessageRegistry => ServiceProvider.Instance.GetService<PrimitiveMessageRegistry>();

        public bool IsPersistance => false;

        private readonly Dictionary<Type, List<RPCData>> rpcsByType;
        private readonly object cacheLock;

        public NetMethodsCache()
        {
            rpcsByType = new Dictionary<Type, List<RPCData>>();
            cacheLock = new object();
        }

        public IReadOnlyList<RPCData> GetRPCs(Type rootType)
        {
            lock (cacheLock)
            {
                if (rpcsByType.TryGetValue(rootType, out List<RPCData> cachedRPCs))
                    return cachedRPCs;

                List<RPCData> rpcs = ScanRPCs(rootType);
                rpcsByType.Add(rootType, rpcs);
                return rpcs;
            }
        }

        public bool TryGetRPC(Type rootType, uint rpcID, out RPCData rpc)
        {
            return TryFindByID(GetRPCs(rootType), rpcID, out rpc);
        }

        public bool TryGetRPC(Type rootType, MethodBase method, out RPCData rpc)
        {
            IReadOnlyList<RPCData> rpcs = GetRPCs(rootType);

            for (int i = 0; i < rpcs.Count; i++)
            {
                if (rpcs[i].Method == method)
                {
                    rpc = rpcs[i];
                    return true;
                }
            }

            rpc = null;
            return false;
        }

        private List<RPCData> ScanRPCs(Type rootType)
        {
            List<RPCData> rpcs = new List<RPCData>();
            Type currentType = rootType;

            while (currentType != null && currentType != typeof(object))
            {
                MethodInfo[] declaredMethods = currentType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic |
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);

                for (int i = 0; i < declaredMethods.Length; i++)
                {
                    RPCAttribute attribute = declaredMethods[i].GetCustomAttribute<RPCAttribute>();

                    if (attribute == null)
                        continue;

                    ValidateMethod(declaredMethods[i], attribute);

                    if (TryFindByID(rpcs, attribute.ID, out RPCData existing))
                        throw new DuplicateRPCIDException($"[RPC({attribute.ID})] is used by {existing.Method.DeclaringType.Name}.{existing.Method.Name} and {declaredMethods[i].DeclaringType.Name}.{declaredMethods[i].Name}");

                    rpcs.Add(new RPCData(declaredMethods[i], attribute.ID, attribute.Target, attribute.Metadata, GetParameterTypes(declaredMethods[i])));
                }

                currentType = currentType.BaseType;
            }

            return rpcs;
        }

        private void ValidateMethod(MethodInfo method, RPCAttribute attribute)
        {
            string methodName = $"{method.DeclaringType.Name}.{method.Name}";

            if (method.IsStatic)
                throw new UnsupportedRPCSignatureException($"{methodName} is static; RPCs must be instance methods of a network root");

            if (method.ReturnType != typeof(void))
                throw new UnsupportedRPCSignatureException($"{methodName} must return void");

            if (method.IsGenericMethod || method.DeclaringType.IsGenericType)
                throw new UnsupportedRPCSignatureException($"{methodName} cannot be generic");

            if ((attribute.Metadata & PacketMetadata.Acknowledge) != 0)
                throw new UnsupportedRPCSignatureException($"{methodName} cannot use the Acknowledge flag");

            if ((method.MethodImplementationFlags & MethodImplAttributes.NoInlining) == 0)
                throw new RPCMethodInlinableException($"{methodName} needs [MethodImpl(MethodImplOptions.NoInlining)] so Harmony can patch every call");

            ParameterInfo[] parameters = method.GetParameters();

            if (parameters.Length > NetRPC.MAX_ARGUMENT_COUNT)
                throw new UnsupportedRPCSignatureException($"{methodName} takes {parameters.Length} parameters; an RPC takes at most {NetRPC.MAX_ARGUMENT_COUNT}");

            for (int i = 0; i < parameters.Length; i++)
            {
                Type parameterType = parameters[i].ParameterType;

                if (parameterType.IsByRef || parameters[i].IsOut)
                    throw new UnsupportedRPCSignatureException($"{methodName} parameter {parameters[i].Name} is ref/out/in");

                if (!PrimitiveMessageRegistry.IsPrimitive(parameterType))
                    throw new UnsupportedRPCSignatureException($"{methodName} parameter {parameters[i].Name} is a {parameterType.Name}; RPC parameters must be one of the 14 fundamental types");
            }
        }

        private static Type[] GetParameterTypes(MethodInfo method)
        {
            ParameterInfo[] parameters = method.GetParameters();
            Type[] parameterTypes = new Type[parameters.Length];

            for (int i = 0; i < parameters.Length; i++)
            {
                parameterTypes[i] = parameters[i].ParameterType;
            }

            return parameterTypes;
        }

        private static bool TryFindByID(IReadOnlyList<RPCData> rpcs, uint rpcID, out RPCData rpc)
        {
            for (int i = 0; i < rpcs.Count; i++)
            {
                if (rpcs[i].ID == rpcID)
                {
                    rpc = rpcs[i];
                    return true;
                }
            }

            rpc = null;
            return false;
        }
    }
}
