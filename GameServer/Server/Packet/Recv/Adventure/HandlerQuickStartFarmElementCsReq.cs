using March7thHoney.Data;
using March7thHoney.GameServer.Server.Packet.Send.Adventure;
using March7thHoney.Kcp;
using March7thHoney.Proto;
using March7thHoney.Util;

namespace March7thHoney.GameServer.Server.Packet.Recv.Adventure;

[Opcode(CmdIds.QuickStartFarmElementCsReq)]
public class HandlerQuickStartFarmElementCsReq : Handler<QuickStartFarmElementCsReq>
{
    protected override async Task OnHandle(Connection connection, PlayerInstance player, QuickStartFarmElementCsReq req)
    {
        // The request carries the FarmElement element id (FarmElementConfig.ID), not the StageID key of
        // FarmElementConfigData; pick the entry for the requested world level, falling back to the player's.
        var elementId = (int)req.PAOFHFLFFHD;
        var worldLevel = (int)req.WorldLevel;

        var candidates = GameData.FarmElementConfigData.Values.Where(c => c.ID == elementId).ToList();
        var config = candidates.FirstOrDefault(c => c.WorldLevel == worldLevel)
                     ?? candidates.FirstOrDefault(c => c.WorldLevel == (int)player.Data.WorldLevel)
                     ?? candidates.OrderByDescending(c => c.WorldLevel).FirstOrDefault();

        Logger.GetByClassName().Info(
            $"QuickStartFarmElement: elementId={elementId} worldLevel={worldLevel} playerWorldLevel={player.Data.WorldLevel} config={(config == null ? "null" : $"stage={config.StageID} wl={config.WorldLevel}")}");

        var battle = config != null
            ? await player.BattleManager!.StartFarmElementStage(config)
            : null;

        if (battle != null)
        {
            player.SceneInstance?.OnEnterStage();
            await connection.SendPacket(new PacketQuickStartFarmElementScRsp(battle, elementId, (int)req.WorldLevel));
        }
        else
        {
            await connection.SendPacket(new PacketQuickStartFarmElementScRsp());
        }
    }
}
