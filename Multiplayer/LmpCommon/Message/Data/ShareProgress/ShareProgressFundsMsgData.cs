using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.ShareProgress
{
    /// <summary>
    /// Data packet for sending funds changes between clients.
    /// </summary>
    public class ShareProgressFundsMsgData : ShareProgressBaseMsgData
    {
        /// <inheritdoc />
        internal ShareProgressFundsMsgData() { }
        public override ShareProgressMessageType ShareProgressMessageType => ShareProgressMessageType.FundsUpdate;

        public double Funds;
        public string Reason;

        /// <summary>LMP-OPM: variação desde o último valor conhecido pelo cliente. NaN = valor absoluto (vindo do servidor).</summary>
        public double Delta = double.NaN;

        public override string ClassName { get; } = nameof(ShareProgressFundsMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Funds);
            lidgrenMsg.Write(Reason);
            lidgrenMsg.Write(Delta);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Funds = lidgrenMsg.ReadDouble();
            Reason = lidgrenMsg.ReadString();
            Delta = lidgrenMsg.ReadDouble();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(double) + sizeof(double);
        }
    }
}
