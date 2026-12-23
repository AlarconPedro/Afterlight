using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.ShareProgress
{
    /// <summary>
    /// Data packet for sending science changes between clients.
    /// </summary>
    public class ShareProgressScienceMsgData : ShareProgressBaseMsgData
    {
        /// <inheritdoc />
        internal ShareProgressScienceMsgData() { }
        public override ShareProgressMessageType ShareProgressMessageType => ShareProgressMessageType.ScienceUpdate;

        public float Science;
        public string Reason;

        /// <summary>LMP-OPM: variação desde o último valor conhecido pelo cliente. NaN = valor absoluto (vindo do servidor).</summary>
        public double Delta = double.NaN;

        public override string ClassName { get; } = nameof(ShareProgressScienceMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Science);
            lidgrenMsg.Write(Reason);
            lidgrenMsg.Write(Delta);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Science = lidgrenMsg.ReadFloat();
            Reason = lidgrenMsg.ReadString();
            Delta = lidgrenMsg.ReadDouble();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(float) + sizeof(double);
        }
    }
}
