using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using MiraAPI.Utilities;
using TownOfPlus.Assets;
using TownOfPlus.GameOver;
using TownOfPlus.Modules;
using TownOfPlus.Utilities;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Roles.Neutral;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Neutral.NeutralKilling;

/// <summary>
///     El Monokuma es un rol Neutral Killing (#D93882). Elige UNA vez a un
///     jugador vivo como su culpable: ese jugador pasa a ser Crewmate vanilla
///     y recibe un único botón Matar. Ambos se reconocen por el color de su
///     nombre. Si el culpable muere, el Monokuma se vuelve Amnesiac; si el
///     Monokuma muere, el culpable recupera su rol anterior. Si en la reunión
///     especial expulsan a un tercero o se salta, ambos ganan.
/// </summary>
public sealed class MonokumaRole(IntPtr cppPtr)
    : NeutralRole(cppPtr), ITownOfUsRole, IWikiDiscoverable
{
    /// <summary>Color propio del Monokuma (#D93882).</summary>
    public static readonly Color32 MonokumaColor = new(0xD9, 0x38, 0x82, 255);

    public string LocaleKey => "Monokuma";
    public string RoleName => "Monokuma";
    public string RoleDescription => "Convierte a un culpable y actúa con él";
    public string RoleLongDescription =>
        "Elige una vez a un jugador vivo y conviértelo en tu culpable.\n" +
        "Debera matar a alguien y esperar a que llamen reunion.\n" +
        "En la reunión especial, si expulsan a un tercero o se salta la votación, ambos ganan.";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    public Color RoleColor => MonokumaColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Custom;
    public RoleAlignment RoleAlignment => RoleAlignment.NeutralKilling;

    [HideFromIl2Cpp]
    public List<CustomButtonWikiDescription> Abilities { get; } =
    [
        new("Culpar",
            "Convierte a un jugador vivo en tu culpable. Solo se puede usar una vez por partida.",
            TownofplusAssets.CulparButton),
        new("Matar (culpable)",
            "Tu culpable puede matar una vez a cualquier jugador excepto a ti.",
            TownofplusAssets.KillCulpableButton),
    ];

    public CustomRoleConfiguration Configuration => new(this)
    {
        // El Monokuma no tiene kill vanilla: su acción es Culpar.
        UseVanillaKillButton = false,

        IconTmp = MiraAPI.Utilities.Assets.TmpSpriteUtils.CreateSpriteAsset(
            TownofplusAssets.MonokumaIcon.LoadAsset(), "TownOfPlus.Role.Neutral.Monokuma", 1.45f),

        Icon = TownofplusAssets.MonokumaIcon,
        OptionsScreenshot = BannersTop.Monokuma,

        // CANTIDAD: 0–15 (0 = desactivado).
        DefaultRoleCount = 1,
        MaxRoleCount = 15,
        DefaultChance = 100,
        CanModifyChance = true,

        HideSettings = false,
        ShowInFreeplay = true,
    };

    public override bool DidWin(GameOverReason gameOverReason)
    {
        try
        {
            return gameOverReason == MiraAPI.GameEnd.CustomGameOver.GameOverReason<MonokumaGameOver>()
                   || base.DidWin(gameOverReason);
        }
        catch
        {
            return base.DidWin(gameOverReason);
        }
    }

    public override void Initialize(PlayerControl player)
    {
        RoleBehaviourStubs.Initialize(this, player);
        MonokumaManager.AsegurarPartida();
        MonokumaManager.RegistrarMonokuma(player);
    }

    public override void Deinitialize(PlayerControl targetPlayer)
    {
        RoleBehaviourStubs.Deinitialize(this, targetPlayer);
        if (targetPlayer.AmOwner)
        {
            MonokumaManager.LimpiarEstadosLocales();
        }
    }
}
