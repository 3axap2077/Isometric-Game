using UnityEngine;

public class MinimalCombatHUD : MonoBehaviour
{
    [SerializeField] private Player_Script player;

    private GUIStyle rankStyle;
    private GUIStyle infoStyle;
    private GUIStyle helpStyle;

    private void Start()
    {
        if (player == null) player = FindAnyObjectByType<Player_Script>();
    }

    private void OnGUI()
    {
        if (player == null) return;
        EnsureStyles();

        // Top-right: Style Rank (D - P)
        if (player.StyleRank != null)
        {
            var rank = player.StyleRank.CurrentRank;
            rankStyle.normal.textColor = GetRankColor(rank);
            GUI.Label(new Rect(Screen.width - 170f, 16f, 150f, 52f), $"STYLE: {rank}", rankStyle);
            GUI.Label(new Rect(Screen.width - 170f, 62f, 155f, 24f),
                $"SPD x{player.StyleRank.MoveSpeedMultiplier:0.00} | CD x{player.StyleRank.SpellCooldownMultiplier:0.00}",
                helpStyle);
        }

        // Bottom-left: Ammo & Cooldowns
        string ammoText = player.IsReloading ? "RELOADING..." : $"AMMO: {player.CurrentAmmo}/{player.MagazineSize}";
        string dashText = player.DashCooldownRemaining > 0f ? $"DASH: {player.DashCooldownRemaining:0.0}s" : "DASH: READY";
        string parryText = player.IsParrying ? "PARRY: ACTIVE" : (player.ParryCooldownRemaining > 0f ? $"PARRY: {player.ParryCooldownRemaining:0.0}s" : "PARRY: READY");
        string spellText = player.SpellCooldownRemaining > 0f ? $"SPELL: {player.SpellCooldownRemaining:0.0}s" : "SPELL: READY";

        GUI.Label(new Rect(18f, Screen.height - 96f, 420f, 24f), $"{ammoText}   |   {spellText}", infoStyle);
        GUI.Label(new Rect(18f, Screen.height - 70f, 420f, 24f), $"{dashText}   |   {parryText}", infoStyle);
        GUI.Label(new Rect(18f, Screen.height - 38f, 680f, 24f),
            "WASD Move | Mouse Aim | LMB Melee | RMB Shoot | R Reload | Q/E Spell | Space/Shift Dash | F/MMB Parry",
            helpStyle);
    }

    private void EnsureStyles()
    {
        if (rankStyle != null) return;
        rankStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
        infoStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
        helpStyle = new GUIStyle(GUI.skin.label) { fontSize = 12 };
    }

    private static Color GetRankColor(StyleRank rank) => rank switch
    {
        StyleRank.D => Color.gray,
        StyleRank.C => Color.white,
        StyleRank.B => new Color(0.3f, 0.8f, 1f),
        StyleRank.A => new Color(0.3f, 1f, 0.45f),
        StyleRank.S => new Color(1f, 0.75f, 0.15f),
        StyleRank.P => new Color(1f, 0.25f, 0.85f),
        _ => Color.white
    };
}
