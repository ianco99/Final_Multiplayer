using System;
using System.Collections.Generic;

namespace NetBanana.Security
{
    internal sealed class PacketTypeCipher
    {
        private readonly byte[] key;
        private readonly NetworkRandomNumberGenerator ivGenerator;
        private readonly Dictionary<uint, byte[]> savedIVByPacketID;
        private readonly List<uint> forgottenPacketIDsBuffer;
        private readonly bool isSavingSkippedIVs;
        private uint nextIVPacketID;

        public byte[] Key => key;
        public int SavedIVCount => savedIVByPacketID.Count;

        public PacketTypeCipher(byte[] key, long ivSeed, bool isSavingSkippedIVs)
        {
            this.key = key;
            this.isSavingSkippedIVs = isSavingSkippedIVs;
            ivGenerator = new NetworkRandomNumberGenerator(ivSeed);
            savedIVByPacketID = new Dictionary<uint, byte[]>();
            forgottenPacketIDsBuffer = new List<uint>();
            nextIVPacketID = 0;
        }

        public byte[] TakeSendingIV(uint packetID)
        {
            ivGenerator.SkipIVs(packetID - nextIVPacketID);
            nextIVPacketID = packetID + 1;
            return ivGenerator.GetIV();
        }

        public bool TryTakeReceivingIV(uint packetID, uint firstMissingPacketID, out byte[] iv)
        {
            if (packetID < nextIVPacketID)
                return savedIVByPacketID.TryGetValue(packetID, out iv);

            uint firstSavedPacketID = packetID;

            if (isSavingSkippedIVs)
                firstSavedPacketID = Math.Min(Math.Max(firstMissingPacketID, nextIVPacketID), packetID);

            ivGenerator.SkipIVs(firstSavedPacketID - nextIVPacketID);

            for (uint skippedPacketID = firstSavedPacketID; skippedPacketID < packetID; skippedPacketID++)
            {
                savedIVByPacketID[skippedPacketID] = ivGenerator.GetIV();
            }

            iv = ivGenerator.GetIV();
            nextIVPacketID = packetID + 1;

            if (isSavingSkippedIVs)
                savedIVByPacketID[packetID] = iv;

            return true;
        }

        public bool HasDiscardedIV(uint packetID) => packetID < nextIVPacketID && !savedIVByPacketID.ContainsKey(packetID);

        public void ForgetIV(uint packetID)
        {
            savedIVByPacketID.Remove(packetID);
        }

        public void ForgetIVsBefore(uint packetID)
        {
            if (savedIVByPacketID.Count == 0)
                return;

            forgottenPacketIDsBuffer.Clear();

            foreach (uint savedPacketID in savedIVByPacketID.Keys)
            {
                if (savedPacketID < packetID)
                    forgottenPacketIDsBuffer.Add(savedPacketID);
            }

            for (int i = 0; i < forgottenPacketIDsBuffer.Count; i++)
            {
                savedIVByPacketID.Remove(forgottenPacketIDsBuffer[i]);
            }
        }
    }
}
