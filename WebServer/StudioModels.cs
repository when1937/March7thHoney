namespace March7thHoney.WebServer;

// Response payloads for /admin/api/studio/* (HSR Studio Web 集成). snake_case keys consumed directly by the page.

public sealed record StudioStatusData(
    string game_dir, string game_dir_source, bool game_dir_valid,
    string server_dir, string lua_dir, bool lua_dir_exists,
    string receipt_dir, bool receipt_dir_exists,
    string muip_url, int uid, string receipt,
    string probe_time, int probe_tables, int probe_reachable,
    string catalog_time, int catalog_tables, int catalog_rows,
    string inventory_path, bool inventory_exists,
    bool server_running, bool client_running);

public sealed record StudioWorkbenchAvatar(
    long id, string name, string en, int rarity, string path_key, string path_zh,
    int max_promotion, int max_rank, int skill_count, int trace_count, int rank_count, int light_cone_count,
    string skill_ids, string element_key = "", string element_zh = "", string side_icon = "");

public sealed record StudioWorkbenchData(
    string catalog_time, int total_rows, int avatar_count, int equip_count,
    List<StudioWorkbenchAvatar> avatars, string meta_time = "", int meta_count = 0, int text_count = 0);

public sealed record StudioExrankRow(
    long avatar_id, string name_key, string desc_key, string name, string desc, string icon,
    string item, string extra, bool has, bool activated, bool can_activate,
    List<string> param_raw, List<string> originals);

public sealed record StudioExrankData(string time, int count, int avatars, List<StudioExrankRow> rows);

public sealed record StudioMetaScanData(int updated, int total, string message);

public sealed record StudioSkillLevel(
    int level, int max_level, string attack_type, string trigger_key,
    double sp_base, double sp_need, double bp_need, double bp_add,
    double stance_damage, string stance_damage_type, List<string> stance_list, List<string> stance_list_originals,
    List<string> param_raw, string desc,
    string template, List<string> originals, Dictionary<string, string> field_originals);

public sealed record StudioSkillInfo(long id, string name, int max_level, List<StudioSkillLevel> levels);

public sealed record StudioPromoField(string field, string label, string value, string original);

public sealed record StudioPromoInfo(int promo, int max_level, List<StudioPromoField> fields);

public sealed record StudioSkillAddInfo(long skill_id, string skill_name, int add);

public sealed record StudioTraceLevel(
    int level, int max_level, string trigger_key, string param_raw, string desc,
    List<string> param_list, List<string> originals);

public sealed record StudioTraceInfo(
    long point_id, int point_type, string anchor_type, string trigger_key, long level_up_skill_id,
    int max_level, List<StudioTraceLevel> levels, string name, string desc, string skill_name);

public sealed record StudioRankInfo(
    long rank_id, int rank, string name_key, string desc_key, string param_raw, string skill_add_level_list,
    string name, string desc, List<string> param_list, List<string> originals, List<StudioSkillAddInfo> skill_adds);

public sealed record StudioEquipSkillLevel(
    int level, int max_level, string template, string desc, List<string> param_raw, List<string> originals);

public sealed record StudioEquipInfo(
    long id, string name, int rarity, string path_key, string path_zh, long skill_id, string skill_name, int max_level,
    int max_rank, int max_promotion, List<StudioEquipSkillLevel> skill_levels, List<StudioPromoInfo> promotions);

public sealed record StudioAvatarDetail(
    long id, string name, string en, int rarity, string path_key, string path_zh, int max_promotion, int max_rank,
    List<StudioSkillInfo> skills, List<StudioTraceInfo> traces, List<StudioRankInfo> ranks,
    List<StudioEquipInfo> light_cones, string element_key, string element_zh, List<long> hidden_skill_ids,
    int light_cone_count, int eidolon, List<StudioPromoInfo> promotions, Dictionary<string, string> skill_field_labels);

public sealed record StudioRunLine(string kind, Dictionary<string, string> fields);

public sealed record StudioRunData(
    string script, string receipt, string reply, string receipt_text, bool has_receipt,
    bool ok, bool retried, List<StudioRunLine> lines, string? error);

public sealed record StudioScriptInfo(string name, long size, long modified);

public sealed record StudioScriptsData(List<StudioScriptInfo> scripts, string lua_dir, int count);

public sealed record StudioScriptContent(string name, string content, long size, long modified);

public sealed record StudioReceiptInfo(string name, long size, long modified);

public sealed record StudioReceiptsData(List<StudioReceiptInfo> receipts, string dir, int count);

public sealed record StudioReceiptContent(string name, string content, long size, long modified);

public sealed record StudioBackupInfo(
    string name, string dir, string summary, long size, string game_dir, string new_container, string new_index, long time);

public sealed record StudioBackupsData(List<StudioBackupInfo> backups, int count);

public sealed record StudioEnvData(
    string game_dir, string game_dir_source, bool valid, string pointer_index, long pointer_len,
    string data_version, List<string> containers, string manifest_status, string manifest_hash,
    bool usable, string config_path);

public sealed record StudioEnvDirData(string game_dir, bool valid, string message);

public sealed record StudioInventoryAvatar(int id, string label, string zh, string en, string variant, int skill_count);

public sealed record StudioCatalogData(int probe_tables, int probe_reachable, int catalog_tables, int catalog_rows, string time);

public sealed record StudioAiChatData(
    string reply, string raw, string? script, List<string> problems, List<March7thHoney.WebServer.Controllers.AdminRoutes.StudioLuaOp> ops);
