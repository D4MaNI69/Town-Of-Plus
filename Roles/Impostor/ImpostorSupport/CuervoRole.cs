using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Options.Impostor.ImpostorSupport;
using TownOfPlus.Utilities;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Impostor.ImpostorSupport;

/// <summary>
///     El Cuervo (Impostor Support) asesina como cualquier impostor. Cada vez
///     que mata, todos los impostores (vivos y muertos) oyen su graznido
///     (owl.wav) y reciben el aviso «EL CUERVO HA ASESINADO»; el propio Cuervo
///     solo oye el graznido. Si la opción está activa, los demás impostores
///     ven además una flecha hacia él.
///     Con Acecho ve flechas hacia todos los jugadores vivos durante unos
///     segundos; las flechas se ocultan cuando el objetivo entra en su visión.
///     Usa el color estándar de los roles impostor.
/// </summary>
public sealed class CuervoRole(IntPtr cppPtr)
    : ImpostorRole(cppPtr), ITownOfUsRole, IWikiDiscoverable
{
    /// <summary>Color estándar de los roles impostor.</summary>
    public static readonly Color32 CuervoColor = Palette.ImpostorRed;

    public string LocaleKey => "Cuervo";
    public string RoleName => "Cuervo";
    public string RoleDescription => "Acecha y caza desde las sombras";
    public string RoleLongDescription =>
        "Asesina como cualquier impostor: al matar, los impostores\n" +
        "oirán tu graznido y sabrán que fuiste tú. Con Acecho ves\n" +
        "flechas hacia todos los jugadores vivos durante unos\n" +
        "segundos";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    public Color RoleColor => CuervoColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Impostor;
    public RoleAlignment RoleAlignment => RoleAlignment.ImpostorSupport;

    [HideFromIl2Cpp] public List<CustomButtonWikiDescription> Abilities { get; } =
    [
        new("Acecho",
            "Revela flechas hacia todos los jugadores vivos durante unos segundos.",
            TownofplusAssets.CuervoAcechoButton),
    ];

    public CustomRoleConfiguration Configuration => new(this)
    {
        IconTmp = TmpSpriteUtils.CreateSpriteAsset(
            TownofplusAssets.CuervoIcon.LoadAsset(), "TownOfPlus.Role.Impostor.Cuervo", 1.45f),

        Icon = TownofplusAssets.CuervoIcon,

        // El graznido del Cuervo también suena en la pantalla de rol.
        IntroSound = SonidosTop.CuervoOwl,

        // Banner de la pagina de ajustes del rol.
        OptionsScreenshot = BannersTop.Cuervo,
        DefaultRoleCount = 0,
        // Sin esto MiraAPI deja la probabilidad en 0% y el rol nunca sale
        // aunque el host suba la cantidad.
        DefaultChance = 100,
        MaxRoleCount = 15,
        HideSettings = false,
        ShowInFreeplay = true,
    };

    public override void Initialize(PlayerControl player)
    {
        RoleBehaviourStubs.Initialize(this, player);
        CuervoManager.ReiniciarPartida();
    }

    public override void Deinitialize(PlayerControl targetPlayer)
    {
        RoleBehaviourStubs.Deinitialize(this, targetPlayer);
        CuervoManager.LimpiarEstadosLocales();
    }

    /// <summary>
    ///     Reloj del rol: flechas de Acecho y flechas del aviso de kill.
    ///     Se ejecuta desde CuervoTickPatch (PlayerControl.FixedUpdate) —
    ///     este rol NO es un MonoBehaviour.
    /// </summary>
    public void CuervoTick()
    {
        try
        {
            CuervoManager.Actualizar();
        }
        catch
        {
            // Un tick del rol nunca debe romper la partida.
        }
    }
}
