using System;
using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace PersonalLoot
{
    /// <summary>
    /// Added to every pickup on every machine, so that host and clients agree on the network layout. When it has an owner,
    /// the server only spawns the pickup on the owner's game: the other clients never receive it.
    /// </summary>
    internal sealed class LootOwner : NetworkBehaviour
    {
        private const uint OwnerBit = 1u;
        private const uint PullBit = 2u;

        /// <summary>Owner for the pickups being created right now. Read in Awake, before the object is network-spawned.</summary>
        public static PlayerCharacterMasterController Spawning;

        private static readonly List<LootOwner> instances = new List<LootOwner>();

        private PlayerCharacterMasterController owner;
        private NetworkInstanceId ownerId = NetworkInstanceId.Invalid;
        private readonly List<GameObject> hiddenParts = new List<GameObject>();
        private bool hiddenHere;
        private Vector3 pullTarget;
        private float pullSpeed;
        private float pullSeconds;

        public PlayerCharacterMasterController Owner => owner;

        public bool IsPersonal => ownerId != NetworkInstanceId.Invalid;

        public static void AddTo(GameObject pickup)
        {
            if (!pickup.GetComponent<LootOwner>())
            {
                pickup.AddComponent<LootOwner>();
            }
        }

        private void Awake()
        {
            if (NetworkServer.active && Spawning)
            {
                owner = Spawning;
                ownerId = Spawning.netId;
            }
            RefreshHostView();
        }

        private void OnEnable()
        {
            instances.Add(this);
        }

        private void OnDisable()
        {
            instances.Remove(this);
        }

        private void Start()
        {
            if (IsPersonal)
            {
                // The host has everybody's items in the same place. If they pushed each other, they would end up somewhere else than on the owner's screen.
                gameObject.layer = LayerIndex.debris.intVal;
                // Only makes pinging a bit easier, and touches the trigger of every other item nearby on every physics step.
                Transform pingVolume = transform.Find("PingVolume");
                if (pingVolume)
                {
                    pingVolume.gameObject.SetActive(false);
                }
            }
        }

        public bool Allows(PlayerCharacterMasterController player)
        {
            return !IsPersonal || (player && player.netId == ownerId);
        }

        public static bool Allows(Component pickup, PlayerCharacterMasterController player)
        {
            return !pickup.TryGetComponent(out LootOwner loot) || loot.Allows(player);
        }

        /// <summary>True on the host for the items of the other players.</summary>
        public static bool IsHiddenHere(Component pickup)
        {
            return pickup.TryGetComponent(out LootOwner loot) && loot.hiddenHere;
        }

        /// <summary>The triggers of the items hidden here stop rays too. This looks through them.</summary>
        public static T WithoutHidden<T>(Func<T> look)
        {
            var parts = new List<(GameObject part, int layer)>();
            foreach (LootOwner loot in instances)
            {
                if (loot.hiddenHere)
                {
                    foreach (Transform part in loot.transform)
                    {
                        parts.Add((part.gameObject, part.gameObject.layer));
                    }
                }
            }
            parts.ForEach(p => p.part.layer = LayerIndex.ignoreRaycast.intVal);
            try
            {
                return look();
            }
            finally
            {
                parts.ForEach(p => p.part.layer = p.layer);
            }
        }

        /// <summary>Fills <paramref name="items"/> with what the player could pick up around a point.</summary>
        public static void FindFor(PlayerCharacterMasterController player, Vector3 centre, float radius, bool shared, bool choices, List<LootOwner> items)
        {
            foreach (LootOwner loot in instances)
            {
                // Chests and scrappers share the picker class, but only what drops from them has a networker.
                bool isItem = loot.GetComponent<GenericPickupController>() || (choices && loot.GetComponent<PickupIndexNetworker>());
                if (isItem
                    && (loot.IsPersonal ? loot.Allows(player) : shared)
                    && (loot.transform.position - centre).sqrMagnitude <= radius * radius
                    && loot.TryGetComponent(out Rigidbody body)
                    && !body.isKinematic)
                {
                    items.Add(loot);
                }
            }
        }

        /// <summary>The game doesn't send the position of items that move after landing, so every machine does the same trip.</summary>
        public void Pull(Vector3 target, float speed, float seconds)
        {
            pullTarget = target;
            pullSpeed = speed;
            pullSeconds = seconds;
            SetDirtyBit(PullBit);
            PulledItem.Begin(gameObject, target, speed, seconds);
        }

        public override float GetNetworkSendInterval()
        {
            return 0f;
        }

        public static void ShareAllOf(PlayerCharacterMasterController player)
        {
            for (int i = instances.Count - 1; i >= 0; i--)
            {
                if (instances[i].IsPersonal && instances[i].owner == player)
                {
                    instances[i].Share();
                }
            }
        }

        public static void ShowAllTo(PlayerCharacterMasterController player)
        {
            foreach (LootOwner loot in instances)
            {
                if (loot.IsPersonal && loot.owner == player)
                {
                    loot.GetComponent<NetworkIdentity>().RebuildObservers(false);
                }
            }
        }

        public void Share()
        {
            owner = null;
            ownerId = NetworkInstanceId.Invalid;
            SetDirtyBit(OwnerBit);
            GetComponent<NetworkIdentity>().RebuildObservers(false);
            RefreshHostView();
        }

        /// <summary>The host's game holds everybody's pickups, so it switches off the ones its own player can't use.</summary>
        private void RefreshHostView()
        {
            if (!NetworkServer.active)
            {
                return;
            }
            bool hide = IsPersonal && !Players.IsLocal(ownerId);
            if (hide == hiddenHere)
            {
                return;
            }
            hiddenHere = hide;
            GetComponent<NetworkIdentity>().isPingable = !hide;
            if (hide)
            {
                foreach (Transform part in transform)
                {
                    // The trigger stays: the owner picks the item up through it.
                    if (part.gameObject.activeSelf && !part.GetComponent<EntityLocator>())
                    {
                        part.gameObject.SetActive(false);
                        hiddenParts.Add(part.gameObject);
                    }
                }
            }
            else
            {
                hiddenParts.ForEach(part => part.SetActive(true));
                hiddenParts.Clear();
            }
            if (TryGetComponent(out Highlight highlight))
            {
                highlight.enabled = !hide;
            }
            if (TryGetComponent(out GenericPickupSoundPlayer sounds))
            {
                sounds.enabled = !hide;
            }
            if (!hide && TryGetComponent(out GenericPickupController pickup))
            {
                pickup.UpdatePickupDisplay();
            }
        }

        public override bool OnCheckObserver(NetworkConnection conn)
        {
            return !IsPersonal || conn == Players.ConnectionOf(owner);
        }

        public override bool OnRebuildObservers(HashSet<NetworkConnection> observers, bool initialize)
        {
            AddObservers(NetworkServer.connections, observers);
            AddObservers(NetworkServer.localConnections, observers);
            return true;
        }

        private void AddObservers(IList<NetworkConnection> connections, HashSet<NetworkConnection> observers)
        {
            foreach (NetworkConnection conn in connections)
            {
                if (conn != null && conn.isReady && OnCheckObserver(conn))
                {
                    observers.Add(conn);
                }
            }
        }

        public override bool OnSerialize(NetworkWriter writer, bool initialState)
        {
            if (!initialState)
            {
                writer.WritePackedUInt32(syncVarDirtyBits);
                if (syncVarDirtyBits == 0u)
                {
                    return false;
                }
            }
            if (initialState || (syncVarDirtyBits & OwnerBit) != 0u)
            {
                writer.Write(ownerId);
            }
            if (!initialState && (syncVarDirtyBits & PullBit) != 0u)
            {
                writer.Write(pullTarget);
                writer.Write(pullSpeed);
                writer.Write(pullSeconds);
            }
            return true;
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            uint changed = initialState ? OwnerBit : reader.ReadPackedUInt32();
            if ((changed & OwnerBit) != 0u)
            {
                ownerId = reader.ReadNetworkId();
            }
            if ((changed & PullBit) != 0u)
            {
                PulledItem.Begin(gameObject, reader.ReadVector3(), reader.ReadSingle(), reader.ReadSingle());
            }
        }
    }
}
