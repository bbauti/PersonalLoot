using System;
using RoR2;
using UnityEngine;

namespace PersonalLoot
{
    /// <summary>Where a drop comes from. Set while the game's own code creates it; anything created outside stays vanilla.</summary>
    internal sealed class DropContext
    {
        public static DropContext Current;

        public readonly Source Source;

        /// <summary>Table to roll the other players' items from. Can be null.</summary>
        public PickupDropTable Table;

        /// <summary>The only player who gets the drop, or null when everybody gets one.</summary>
        public readonly PlayerCharacterMasterController Owner;

        /// <summary>Choices in a void potential, so each player rolls as many as the original.</summary>
        public readonly int OptionCount;

        /// <summary>The game already drops some rewards once per player: those that would be too many are not created.</summary>
        public int DropsLeft;

        private DropContext(Source source, PickupDropTable table, PlayerCharacterMasterController owner, int optionCount, int drops)
        {
            Source = source;
            Table = table;
            Owner = owner;
            OptionCount = optionCount;
            DropsLeft = drops;
        }

        public static Scope Begin(Source source, PickupDropTable table, PlayerCharacterMasterController owner = null, int optionCount = 0, int drops = int.MaxValue)
        {
            var scope = new Scope(Current);
            Current = new DropContext(source, table, owner, optionCount, drops);
            return scope;
        }

        /// <summary>Drops created inside stay vanilla.</summary>
        public static Scope Suspend()
        {
            var scope = new Scope(Current);
            Current = null;
            return scope;
        }

        internal readonly struct Scope : IDisposable
        {
            private readonly DropContext previous;

            public Scope(DropContext previous)
            {
                this.previous = previous;
            }

            public void Dispose()
            {
                Current = previous;
            }
        }
    }

    /// <summary>Carries the context from the moment a droplet is thrown until it lands.</summary>
    internal sealed class DropTag : MonoBehaviour
    {
        public DropContext Context;
    }
}
