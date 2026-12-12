using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using MiraAPI.Utilities;
using TownOfPlus.Assets;
using TownOfPlus.Utilities;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Roles.Neutral;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Neutral.NeutralOutlier;

/// <summary>
///     La Anomalía es un rol Neutral Outlier (#8064B8) sin habilidades, pero
///     con las MISMAS tareas que la sala configure (cantidad de comunes,
///     largas y cortas del host, igual que un tripulante). Mientras sea
///     Anomalía es INMUNE a cualquier muerte o habilidad dirigida: el intento
///     se detecta, pero el efecto NO se aplica. Al primer intento válido se
///     convierte en un rol ALEATORIO de la facción del atacante (impostor →
///     impostor; tripulante → tripulante; neutral → neutral), tomado del pool
///     habilitado en la sala y nunca Anomalía. La conversión solo puede
///     ocurrir UNA vez por partida.
/// </summary>
public sealed class AnomaliaRole(IntPtr cppPtr)
    : NeutralRole(cppPtr), ITownOfUsRole, IWikiDiscoverable
{
    /// <summary>Color propio de la Anomalía (#8064B8).</summary>
    public static readonly Color32 AnomaliaColor = new(0x80, 0x64, 0xB8, 255);

    public string LocaleKey => "Anomalia";
    public string RoleName => "Anomalía";
    public string RoleDescription => "Inmune hasta que alguien interactúe contigo";
    public string RoleLongDescription =>
        "Te conviertes en un rol aleatorio de la facción del atacante.\n" +
        "Esta conversión solo puede ocurrir una vez por partida.";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    public Color RoleColor => AnomaliaColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Custom;
    public RoleAlignment RoleAlignment => RoleAlignment.NeutralOutlier;

    /// <summary>La Anomalía no tiene ninguna habilidad.</summary>
    [HideFromIl2Cpp]
    public List<CustomButtonWikiDescription> Abilities { get; } = [];

    public CustomRoleConfiguration Configuration => new(this)
    {
        // Sin kill vanilla: la Anomalía no ataca.
        UseVanillaKillButton = false,

        IconTmp = MiraAPI.Utilities.Assets.TmpSpriteUtils.CreateSpriteAsset(
            TownofplusAssets.AnomaliaIcon.LoadAsset(), "TownOfPlus.Role.Neutral.Anomalia", 1.45f),

        Icon = TownofplusAssets.AnomaliaIcon,
        OptionsScreenshot = BannersTop.Anomalia,

        // CANTIDAD: 0–15 (0 = desactivado).
        DefaultRoleCount = 0,
        MaxRoleCount = 15,
        DefaultChance = 100,
        CanModifyChance = true,

        HideSettings = false,
        ShowInFreeplay = true,
    };

    /// <summary>
    ///     La Anomalía tiene las MISMAS tareas que la sala configure: el
    ///     ajuste base asigna las tareas según los sliders del host (# de
    ///     comunes, largas y cortas), igual que un tripulante. Antes se
    ///     borraban con ClearTasks y quedaba sin tareas.
    /// </summary>
    public override void AdjustTasks(PlayerControl player)
    {
        RoleBehaviourStubs.AdjustTasks(this, player);
    }

    public override void Initialize(PlayerControl player)
    {
        RoleBehaviourStubs.Initialize(this, player);

        if (!player.AmOwner)
        {
            return;
        }

        try
        {
            Helpers.CreateAndShowNotification(
                "<b>¡Eres la Anomalía!</b>\n" +
                "Espera que interactuen contigo. ",
                Color.white, new Vector3(0f, 1f, -20f),
                spr: TownofplusAssets.AnomaliaIcon.LoadAsset());
        }
        catch
        {
            // Sin notificación no pasa nada.
        }
    }
}
