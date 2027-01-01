using System.Collections.Generic;
using RoR2;
using UnityEngine;
using UnityEngine.Networking;

namespace PersonalLoot
{
    /// <summary>Who has already used a shop terminal or chest that stays open for the others. Present on every machine.</summary>
    internal sealed class PersonalUse : NetworkBehaviour
    {
        private const uint UsersBit = 1u;

        private readonly List<NetworkInstanceId> users = new List<NetworkInstanceId>();
        private bool closedHere;

        /// <summary>Server only: who is paying, or was the last to pay.</summary>
        public PlayerCharacterMasterController Buyer;

        /// <summary>Server only: what a chest gave so far, so that the next player gets something else.</summary>
        public readonly List<PickupIndex> Given = new List<PickupIndex>();

        /// <summary>Server only: what each player picked up from a chest. The Artifact of Delusion asks about it.</summary>
        public readonly Dictionary<PlayerCharacterMasterController, PickupIndex> Taken = new Dictionary<PlayerCharacterMasterController, PickupIndex>();

        public static void AddTo(GameObject interactable)
        {
            if (!interactable.GetComponent<PersonalUse>()
                && (interactable.GetComponent<ShopTerminalBehavior>() || interactable.GetComponent<ChestBehavior>() || interactable.GetComponent<OptionChestBehavior>()))
            {
                interactable.AddComponent<PersonalUse>();
            }
        }

        public bool UsedBy(PlayerCharacterMasterController player)
        {
            return player && users.Contains(player.netId);
        }

        /// <summary>True when somebody other than the buyer can still use it.</summary>
        public bool OthersLeft()
        {
            foreach (PlayerCharacterMasterController player in Players.Connected())
            {
                if (player != Buyer && !UsedBy(player))
                {
                    return true;
                }
            }
            return false;
        }

        public void MarkUsed()
        {
            if (!UsedBy(Buyer))
            {
                users.Add(Buyer.netId);
                SetDirtyBit(UsersBit);
                CloseForLocalPlayer();
            }
        }

        /// <summary>Only this game's view: the object is still open for the other players. The host's animation must not drop anything.</summary>
        private void CloseForLocalPlayer()
        {
            if (closedHere || !users.Exists(Players.IsLocal))
            {
                return;
            }
            closedHere = true;
            if (TryGetComponent(out ShopTerminalBehavior terminal))
            {
                if (terminal.pickupDisplay)
                {
                    terminal.pickupDisplay.gameObject.SetActive(false);
                }
                if (terminal.animator)
                {
                    terminal.animator.PlayInFixedTime("Closing", terminal.animator.GetLayerIndex("Body"));
                }
                Util.PlaySound("Play_UI_tripleChestShutter", gameObject);
                return;
            }
            Animator animator = TryGetComponent(out ModelLocator model) && model.modelTransform ? model.modelTransform.GetComponent<Animator>() : null;
            if (animator)
            {
                EntityStates.EntityState.PlayAnimationOnAnimator(animator, "Body", "Opening", "Opening.playbackRate", 1f);
            }
            if (TryGetComponent(out SfxLocator sounds))
            {
                Util.PlaySound(sounds.openSound, gameObject);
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
            writer.WritePackedUInt32((uint)users.Count);
            foreach (NetworkInstanceId user in users)
            {
                writer.Write(user);
            }
            return true;
        }

        public override void OnDeserialize(NetworkReader reader, bool initialState)
        {
            if (!initialState && reader.ReadPackedUInt32() == 0u)
            {
                return;
            }
            users.Clear();
            for (uint left = reader.ReadPackedUInt32(); left > 0; left--)
            {
                users.Add(reader.ReadNetworkId());
            }
            CloseForLocalPlayer();
        }
    }
}
