namespace Moba.Battle
{
    /// <summary>每局由权威端独占，编号从 1 开始。耗尽时抛出溢出异常，不回绕或复用。</summary>
    public sealed class BattleEntityIdAllocator
    {
        private uint _lastId;
        internal void ReserveThrough(uint id) => _lastId = System.Math.Max(_lastId, id);

        public uint LastId => _lastId;

        public BattleEntityId Allocate() => new BattleEntityId(checked(++_lastId));

        public bool IsAllocated(BattleEntityId id) => id.IsValid && id.Value <= _lastId;
    }
}
