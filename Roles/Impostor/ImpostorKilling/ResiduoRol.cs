using System;
using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Utilities;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Impostor.ImpostorKilling;

/// <summary>
///     El Residuo (Impostor Killing, rojo impostor) abandona su cuerpo dentro
///     de un ducto y controla un LIMO independiente con visión reducida.
///     Mientras dura el limo solo puede moverse con WASD: no puede matar,
///     ventilar, usar el mapa ni habilidades del cuerpo.
///     Si hay EXACTAMENTE 1 jugador vivo cerca, el limo lo atrapa y lo
///     ralentiza un 75%. Al agotarse el tiempo, el limo explota y mata a esa
///     víctima; después el Residuo vuelve a su cuerpo y sale del ducto solo.
///     El limo NO es un PlayerControl: nadie puede seleccionarlo, matarlo ni
///     usar habilidades contra él.
/// </summary>
public sealed class ResiduoRole(IntPtr cppPtr)
    : ImpostorRole(cppPtr), ITownOfUsRole, IWikiDiscoverable
{
    /// <summary>Color propio del Residuo: rojo impostor estándar.</summary>
    public static readonly Color32 ResiduoColor = Palette.ImpostorRed;

    public string LocaleKey => "Residuo";
    public string RoleName => "Residuo";
    public string RoleDescription => "Deja tu cuerpo y arrasa como un limo explosivo";
    public string RoleLongDescription =>
        "Deja tu cuerpo en un ducto y controla un slime explosivo.\n" +
        "Solo podras asesinar a 1 jugador al terminar tu temporizador de slime\n" +
        "Si hay mas de 1 jugador ninguno morira\n";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    public Color RoleColor => ResiduoColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Impostor;
    public RoleAlignment RoleAlignment => RoleAlignment.ImpostorKilling;

    [HideFromIl2Cpp] public List<CustomButtonWikiDescription> Abilities { get; } =
    [
        new("Dejar Cuerpo",
            "Deja tu cuerpo brevemente. Durante ese tiempo pasaras a ser el slime. " +
            "Podras matar a cualquier jugador que este cerca del slime siempre y cuando " +
            "este solo, si hay mas de 1 no mataras a nadie. " +
            "Cuida tu cuerpo, no querras dejarlo solo.",
            TownofplusAssets.ResiduoDejarCuerpoButton),
    ];

    public CustomRoleConfiguration Configuration => new(this)
    {
        // El Residuo SÍ conserva el botón de kill vanilla desde el inicio.
        // (Antes estaba en false y por eso no aparecía hasta usar Dejar Cuerpo.)
        UseVanillaKillButton = true,

        IconTmp = MiraAPI.Utilities.Assets.TmpSpriteUtils.CreateSpriteAsset(
            TownofplusAssets.ResiduoIcon.LoadAsset(), "TownOfPlus.Role.Impostor.Residuo", 1.45f),

        Icon = TownofplusAssets.ResiduoIcon,

        // Sonido de la pantalla de rol: Resources/Sound/ResiduoIntro.wav
        IntroSound = SonidosTop.ResiduoIntro,

        // Banner de la página de ajustes del rol.
        OptionsScreenshot = BannersTop.Residuo,

        // CANTIDAD: 0–15 (0 = desactivado).
        DefaultRoleCount = 1,
        MaxRoleCount = 15,
        DefaultChance = 100,
        CanModifyChance = true,

        HideSettings = false,
        ShowInFreeplay = true,
    };

    public override void Initialize(PlayerControl player)
    {
        RoleBehaviourStubs.Initialize(this, player);
    }

    public override void Deinitialize(PlayerControl targetPlayer)
    {
        RoleBehaviourStubs.Deinitialize(this, targetPlayer);

        if (targetPlayer.AmOwner)
        {
            ResiduoManager.ReiniciarTodo();
        }
    }
}
