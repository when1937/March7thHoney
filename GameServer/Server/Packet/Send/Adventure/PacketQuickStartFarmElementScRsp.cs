using March7thHoney.GameServer.Game.Battle;
using March7thHoney.Kcp;
using March7thHoney.Proto;

namespace March7thHoney.GameServer.Server.Packet.Send.Adventure;

public class PacketQuickStartFarmElementScRsp : BasePacket
{
    public PacketQuickStartFarmElementScRsp() : base(CmdIds.QuickStartFarmElementScRsp)
    {
        var rsp = new QuickStartFarmElementScRsp
        {
            Retcode = 1
        };

        SetData(rsp);
    }

    public PacketQuickStartFarmElementScRsp(BattleInstance battle, int elementId, int worldLevel) : base(
        CmdIds.QuickStartFarmElementScRsp)
    {
        var rsp = new QuickStartFarmElementScRsp
        {
            PAOFHFLFFHD = (uint)elementId,
            WorldLevel = (uint)worldLevel,
            BattleInfo = battle.ToProto()
        };

        SetData(rsp);
    }
}
