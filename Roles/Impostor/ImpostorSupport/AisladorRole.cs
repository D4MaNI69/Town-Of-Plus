using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Options.Impostor.ImpostorSupport;
using TownOfPlus.Utilities;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Impostor.ImpostorSupport;

/// <summary>
///     El Aislador (Impostor Support) marca jugadores vivos con Soplar y los
///     encierra en una burbuja con Burbuja (3 s sin moverse ni usar botones).
///     Con Escudo se protege a sí mismo: burbuja que lo sigue, inmune a kills
///     durante unos segundos (copiado del escudo/barrier de TOU Mira), aunque
///     mientras dura no puede usar Soplar ni Burbuja.
///     Usa el color estándar de los roles impostor.
/// </summary>
public sealed class AisladorRole(IntPtr cppPtr)
    : ImpostorRole(cppPtr), ITownOfUsRole, IWikiDiscoverable
{
    /// <summary>Color estándar de los roles impostor.</summary>
    public static readonly Color32 AisladorColor = Palette.ImpostorRed;

    public string LocaleKey => "Aislador";
    public string RoleName => "Aislador";
    public string RoleDescription => "Aísla a otros con burbujas";
    public string RoleLongDescription =>
        "Marca jugadores con Soplar y enciérralos a todos\n" +
        "con Burbuja: quedan atrapados el tiempo configurado\n" +
        "sin moverse ni usar habilidades. También puedes\n" +
        "protegerte con Escudo: una burbuja te sigue y eres\n" +
        "inmune a asesinatos.";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    public Color RoleColor => AisladorColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Impostor;
    public RoleAlignment RoleAlignment => RoleAlignment.ImpostorSupport;

    [HideFromIl2Cpp] public List<CustomButtonWikiDescription> Abilities { get; } =
    [
        new("Soplar",
            "Marca a un jugador vivo con tu color (solo tú lo ves).",
            TownofplusAssets.AisladorSoplarButton),
        new("Burbuja",
            "Encierra a TODOS los marcados el tiempo configurado: sin moverse ni usar botones.",
            TownofplusAssets.AisladorBurbujaButton),
        new("Escudo",
            "Una burbuja te sigue y eres inmune a kills mientras dure.",
            TownofplusAssets.AisladorEscudoButton),
    ];

    public CustomRoleConfiguration Configuration => new(this)
    {
        IconTmp = MiraAPI.Utilities.Assets.TmpSpriteUtils.CreateSpriteAsset(
            TownofplusAssets.AisladorIcon.LoadAsset(), "TownOfPlus.Role.Crewmate.Aislador", 1.45f),

        Icon = TownofplusAssets.AisladorIcon,

        // Sonido de la pantalla de rol (igual que Kamikaze/Francotirador):
        // suena SOLO durante la intro que muestra tu rol.
        IntroSound = SonidosTop.AisladorIntro,

        // Banner de la pagina de ajustes del rol.
        OptionsScreenshot = BannersTop.Aislador,
        DefaultRoleCount = 0,
        MaxRoleCount = 1,
        HideSettings = false,
        ShowInFreeplay = true,
    };

    public override void Initialize(PlayerControl player)
    {
        RoleBehaviourStubs.Initialize(this, player);
        AisladorManager.ReiniciarPartida();
    }

    public override void Deinitialize(PlayerControl targetPlayer)
    {
        RoleBehaviourStubs.Deinitialize(this, targetPlayer);
        AisladorManager.LimpiarEstadosLocales();
    }

    /// <summary>
    ///     Reloj del rol: burbujas, escudo y tinte de nombres. Se ejecuta desde
    ///     AisladorTickPatch (PlayerControl.FixedUpdate) — este rol NO es un
    ///     MonoBehaviour, por lo que un FixedUpdate privado nunca se llamaría.
    /// </summary>
    public void AisladorTick()
    {
        try
        {
            AisladorManager.Actualizar();
        }
        catch
        {
            // Un tick del rol nunca debe romper la partida.
        }
    }
}
