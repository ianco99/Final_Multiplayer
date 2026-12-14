using System;
using System.Collections.Generic;
using System.Reflection;
using ianco99.ToolBox.Events;
using ianco99.ToolBox.Services;
using NetBanana.Authority;
using NetBanana.Connections;
using NetBanana.Factory.Events;
using NetBanana.Logs;
using NetBanana.RPC;
using NetBanana.Sync;

namespace NetBanana.Factory
{
    public sealed class NetworkFactory : IService
    {
        public const uint REGISTRY_ROOT_ID = 0;
        public const uint FIRST_SPAWNED_NETWORK_ID = 1000;

        public bool IsPersistance => false;

        private SnapshotTaker SnapshotTaker => ServiceProvider.Instance.GetService<SnapshotTaker>();
        private NetworkAuthorityRegistry NetworkAuthority => ServiceProvider.Instance.GetService<NetworkAuthorityRegistry>();
        private NetFieldsCache NetFieldsCache => ServiceProvider.Instance.GetService<NetFieldsCache>();
        private EventBus EventBus => ServiceProvider.Instance.GetService<EventBus>();
        private RPCMapper RPCMapper => ServiceProvider.Instance.GetService<RPCMapper>();

        private readonly Dictionary<int, Type> typeByTypeID;
        private readonly Dictionary<Type, int> typeIDByType;
        private readonly HashSet<int> ownerAuthorityTypeIDs;
        private readonly Dictionary<uint, object> modelByNetworkID;
        private readonly Dictionary<object, uint> networkIDByModel;
        private readonly HashSet<uint> foreignNetworkIDs;
        private readonly List<Assembly> scannedAssemblies;
        private NetworkRegistry registry;
        private uint nextNetworkID;

        internal NetworkRegistry Registry => registry;

        public NetworkFactory()
        {
            typeByTypeID = new Dictionary<int, Type>();
            typeIDByType = new Dictionary<Type, int>();
            ownerAuthorityTypeIDs = new HashSet<int>();
            modelByNetworkID = new Dictionary<uint, object>();
            networkIDByModel = new Dictionary<object, uint>(new ReferenceComparer());
            foreignNetworkIDs = new HashSet<uint>();
            scannedAssemblies = new List<Assembly>();
            nextNetworkID = FIRST_SPAWNED_NETWORK_ID;
        }

        public void Init()
        {
            registry = new NetworkRegistry();
            uint registryRootID = RegisterStaticModel(registry);

            if (registryRootID != REGISTRY_ROOT_ID)
                throw new InvalidOperationException($"The network registry must be the first static root, got id {registryRootID}");
        }

        public void RegisterAssembly(Assembly assembly)
        {
            if (scannedAssemblies.Contains(assembly))
                return;

            scannedAssemblies.Add(assembly);
            Type[] types = assembly.GetTypes();

            for (int i = 0; i < types.Length; i++)
            {
                NetworkObjectAttribute attribute = types[i].GetCustomAttribute<NetworkObjectAttribute>();

                if (attribute == null)
                    continue;

                if (typeByTypeID.TryGetValue(attribute.TypeID, out Type existingType))
                    throw new UnknownNetworkTypeException($"[NetworkObject({attribute.TypeID})] is used by {existingType.Name} and {types[i].Name}");

                NetFieldsCache.Validate(types[i]);
                RPCMapper.PatchRPCs(types[i]);
                typeByTypeID.Add(attribute.TypeID, types[i]);
                typeIDByType.Add(types[i], attribute.TypeID);

                if (types[i].GetCustomAttribute<OwnerAuthorityAttribute>() != null)
                    ownerAuthorityTypeIDs.Add(attribute.TypeID);
            }
        }

        public uint RegisterStaticModel(object model)
        {
            NetFieldsCache.Validate(model.GetType());
            RPCMapper.PatchRPCs(model.GetType());
            uint rootID = SnapshotTaker.RegisterStaticRoot(model);
            modelByNetworkID.Add(rootID, model);
            networkIDByModel.Add(model, rootID);
            NetworkAuthority.SetOwner(rootID, Peer.SERVER_CLIENT_ID, false);
            return rootID;
        }

        public void RegisterOwnedModel(uint rootID, object model, int ownerClientID, bool isOwnerOnly)
        {
            NetFieldsCache.Validate(model.GetType());
            RPCMapper.PatchRPCs(model.GetType());
            SnapshotTaker.RegisterRoot(rootID, model, isOwnerOnly);
            modelByNetworkID[rootID] = model;
            networkIDByModel[model] = rootID;
            NetworkAuthority.SetOwner(rootID, ownerClientID, false);
        }

        public void UnregisterModel(uint rootID)
        {
            if (!modelByNetworkID.TryGetValue(rootID, out object model))
                return;

            SnapshotTaker.UnregisterRoot(rootID);
            modelByNetworkID.Remove(rootID);
            networkIDByModel.Remove(model);
            NetworkAuthority.RemoveOwner(rootID);
        }

        public uint Spawn(int typeID, int ownerClientID)
        {
            if (!NetworkAuthority.IsLocalAuthority(REGISTRY_ROOT_ID))
            {
                NetBananaConsole.Error($"Only the registry authority can spawn (type {typeID})");
                return 0;
            }

            if (!typeByTypeID.ContainsKey(typeID) && !NetworkAuthority.IsServer)
                throw new UnknownNetworkTypeException($"No [NetworkObject({typeID})] type is registered");

            uint networkID = nextNetworkID;
            nextNetworkID++;

            NetworkRecord record = new NetworkRecord(networkID, typeID, ownerClientID, NetworkRecord.STATE_ALIVE);
            registry.AddRecord(record);
            Instantiate(record);
            return networkID;
        }

        public void Despawn(uint networkID)
        {
            if (!NetworkAuthority.IsLocalAuthority(REGISTRY_ROOT_ID))
            {
                NetBananaConsole.Error($"Only the registry authority can despawn {networkID}");
                return;
            }

            registry.SetState(networkID, NetworkRecord.STATE_DEAD);
            Destroy(networkID);
        }

        public void RequestSpawn(int typeID)
        {
            if (NetworkAuthority.IsLocalAuthority(REGISTRY_ROOT_ID))
            {
                Spawn(typeID, NetworkAuthority.LocalClientID);
                return;
            }

            registry.RequestSpawn(typeID);
        }

        public void SpawnForInvoker(int typeID)
        {
            Spawn(typeID, NetworkAuthority.InvokingClientID);
        }

        public void DespawnForInvoker(uint networkID)
        {
            if (!registry.TryGetRecord(networkID, out NetworkRecord record))
                return;

            int invokingClientID = NetworkAuthority.InvokingClientID;

            if (invokingClientID != record.ownerClientID && invokingClientID != Peer.SERVER_CLIENT_ID)
            {
                NetBananaConsole.Warning($"Client {invokingClientID} cannot despawn {networkID} owned by {record.ownerClientID}");
                return;
            }

            Despawn(networkID);
        }

        public void Reconcile()
        {
            IReadOnlyList<NetworkRecord> records = registry.Records;

            for (int i = 0; i < records.Count; i++)
            {
                NetworkRecord record = records[i];
                bool isInstantiated = modelByNetworkID.ContainsKey(record.networkID) || foreignNetworkIDs.Contains(record.networkID);

                if (record.state == NetworkRecord.STATE_ALIVE && !isInstantiated && record.networkID >= FIRST_SPAWNED_NETWORK_ID)
                    Instantiate(record);
                else if (record.state == NetworkRecord.STATE_DEAD && isInstantiated)
                    Destroy(record.networkID);
            }
        }

        public bool TryGetModel(uint networkID, out object model) => modelByNetworkID.TryGetValue(networkID, out model);
        public bool TryGetNetworkID(object model, out uint networkID) => networkIDByModel.TryGetValue(model, out networkID);
        public bool TryGetRecord(uint networkID, out NetworkRecord record) => registry.TryGetRecord(networkID, out record);
        public bool TryGetTypeID(Type type, out int typeID) => typeIDByType.TryGetValue(type, out typeID);
        public bool IsForeign(uint networkID) => foreignNetworkIDs.Contains(networkID);

        public void CollectModels<ModelType>(List<ModelType> models) where ModelType : class
        {
            models.Clear();

            foreach (object model in modelByNetworkID.Values)
            {
                if (model is ModelType typedModel)
                    models.Add(typedModel);
            }
        }

        private void Instantiate(NetworkRecord record)
        {
            if (!typeByTypeID.TryGetValue(record.typeID, out Type type))
            {
                if (!NetworkAuthority.IsServer)
                    throw new UnknownNetworkTypeException($"Record {record.networkID} has unknown type {record.typeID}");

                foreignNetworkIDs.Add(record.networkID);
                NetworkAuthority.SetOwner(record.networkID, record.ownerClientID, false);
                return;
            }

            object model = Activator.CreateInstance(type, true);
            modelByNetworkID.Add(record.networkID, model);
            networkIDByModel.Add(model, record.networkID);
            NetworkAuthority.SetOwner(record.networkID, record.ownerClientID, ownerAuthorityTypeIDs.Contains(record.typeID));
            SnapshotTaker.RegisterRoot(record.networkID, model, false);

            if (record.networkID >= nextNetworkID)
                nextNetworkID = record.networkID + 1;

            EventBus.Raise<NetworkObjectSpawnedEvent>(record.networkID, record.typeID, record.ownerClientID);
        }

        private void Destroy(uint networkID)
        {
            if (foreignNetworkIDs.Remove(networkID))
            {
                NetworkAuthority.RemoveOwner(networkID);
                return;
            }

            if (!modelByNetworkID.TryGetValue(networkID, out object model))
                return;

            int typeID = typeIDByType.TryGetValue(model.GetType(), out int foundTypeID) ? foundTypeID : -1;
            UnregisterModel(networkID);
            EventBus.Raise<NetworkObjectDespawnedEvent>(networkID, typeID);
        }
    }
}
