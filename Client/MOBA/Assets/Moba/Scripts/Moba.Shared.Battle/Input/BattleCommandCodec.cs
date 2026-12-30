using System;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>业务参数紧随 BattleInput 公共头，只有当前指令和目标需要的字段进入报文。</summary>
    public static class BattleCommandCodec
    {
        // Slot + (OverrideBuffInstanceId 或 BeginCommandSeq) + Kind + 两个 UInt32 或定点坐标。
        private const int MaxPayloadBytes = 1 + 5 + 1 + 8;

        public static bool TryEncode(uint commandSeq, ulong targetFrameID, in BattleCommand command,
            out byte[] message, out BattleInput input)
        {
            if (command.Validate(commandSeq) != BattleCommandResult.Accepted)
            {
                message = null;
                input = default;
                return false;
            }

            Span<byte> bytes = stackalloc byte[MaxPayloadBytes];
            var writer = new BattleWriter(bytes);
            if (command.Type == BattleCommandType.MoveDirection)
            {
                writer.WriteByte(unchecked((byte)command.Movement.DirectionX));
                writer.WriteByte(unchecked((byte)command.Movement.DirectionY));
            }
            else
            {
                writer.WriteByte((byte)command.Slot);
                if (command.Type is BattleCommandType.ReleaseAbility or BattleCommandType.CancelAbility)
                {
                    writer.WriteVarUInt32(command.BeginCommandSeq);
                }
                else
                {
                    writer.WriteVarUInt32(command.OverrideBuffInstanceId);
                }
                if (command.Type != BattleCommandType.CancelAbility)
                {
                    WriteTarget(ref writer, command.Target);
                }
            }
            return BattleInputCodec.TryEncode(commandSeq, targetFrameID, (byte)command.Type, writer.WrittenSpan,
                out message, out input);
        }

        public static BattleCommandResult Decode(in BattleInput input, out BattleCommand command)
        {
            command = default;
            try
            {
                var reader = new BattleReader(input.Payload.Span);
                var type = (BattleCommandType)input.CommandType;
                BattleCommand decoded;
                if (type == BattleCommandType.MoveDirection)
                {
                    decoded = BattleCommand.MoveDirection(unchecked((sbyte)reader.ReadByte()), unchecked((sbyte)reader.ReadByte()));
                }
                else
                {
                    var slot = (AbilitySlot)reader.ReadByte();
                    switch (type)
                    {
                        case BattleCommandType.CastAbility:
                        case BattleCommandType.BeginAbility:
                            uint grant = reader.ReadVarUInt32();
                            var target = ReadTarget(ref reader);
                            decoded = type == BattleCommandType.CastAbility
                                ? BattleCommand.CastAbility(slot, target, grant) : BattleCommand.BeginAbility(slot, target, grant);
                            break;
                        case BattleCommandType.ReleaseAbility:
                            uint begin = reader.ReadVarUInt32();
                            decoded = BattleCommand.ReleaseAbility(slot, begin, ReadTarget(ref reader));
                            break;
                        case BattleCommandType.CancelAbility:
                            decoded = BattleCommand.CancelAbility(slot, reader.ReadVarUInt32());
                            break;
                        default:
                            return BattleCommandResult.InvalidCommand;
                    }
                }
                reader.RequireEnd();
                var result = decoded.Validate(input.CommandSeq);
                if (result == BattleCommandResult.Accepted)
                {
                    command = decoded;
                }
                return result;
            }
            catch (InvalidDataException)
            {
                return BattleCommandResult.InvalidCommand;
            }
        }

        private static void WriteTarget(ref BattleWriter writer, BattleTarget target)
        {
            writer.WriteByte((byte)target.Kind);
            switch (target.Kind)
            {
                case BattleTargetKind.Direction:
                case BattleTargetKind.Point:
                    writer.WriteVector2Int32(target.Vector, BattleMovementCodec.Precision);
                    break;
                case BattleTargetKind.Entity:
                    writer.WriteUInt32(target.EntityId.Value);
                    break;
                case BattleTargetKind.EntityPair:
                    writer.WriteUInt32(target.EntityId.Value);
                    writer.WriteUInt32(target.SecondEntityId.Value);
                    break;
            }
        }

        private static BattleTarget ReadTarget(ref BattleReader reader) => (BattleTargetKind)reader.ReadByte() switch
        {
            BattleTargetKind.None => BattleTarget.None,
            BattleTargetKind.Direction => BattleTarget.FromDirection(reader.ReadVector2Int32(BattleMovementCodec.Precision)),
            BattleTargetKind.Point => BattleTarget.FromPoint(reader.ReadVector2Int32(BattleMovementCodec.Precision)),
            BattleTargetKind.Entity => BattleTarget.FromEntity(new BattleEntityId(reader.ReadUInt32())),
            BattleTargetKind.EntityPair => BattleTarget.FromEntityPair(new BattleEntityId(reader.ReadUInt32()),
                new BattleEntityId(reader.ReadUInt32())),
            _ => throw new InvalidDataException("Unknown battle target kind.")
        };
    }
}
