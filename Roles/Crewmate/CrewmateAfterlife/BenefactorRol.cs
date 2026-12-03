using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using MiraAPI.Utilities;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Utilities;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Crewmate.CrewmateAfterlife;

/// <summary>
///     BENEFACTOR — afterlife (post-mortem) de tripulante, color #FFD166.
///     Un tripulante muerto que, al completar tareas siendo fantasma, entrega
///     UN modificador aleatorio a UN tripulante VIVO aleatorio.
///
///     Sigue el mismo patrón que el Cerrajero/Huésped:
///     - NUNCA se asigna al inicio de la partida (IsDraftable = false +
///       AfterlifeGhostRolePatch lo excluye del pool inicial).
///     - El host lo otorga tras una reunión (ExileController.WrapUp +
///       AfterlifeManager), también a jugadores asesinados/adivinados.
///     - La detección de tareas se hace con CompleteTaskEvent de MiraAPI en el
///       cliente del propio Benefactor; el host elige el objetivo y el
///       modificador y los aplica con RpcAddModifier (canal oficial).
/// </summary>
public sealed class BenefactorRole(IntPtr cppPtr)
    : CrewmateRole(cppPtr), ITownOfUsRole, IWikiDiscoverable, IGhostRole
{
    /// <summary>Color del Benefactor — #FFD166 (RGB 255,209,102).</summary>
    public static readonly Color32 BenefactorColor = new(0xFF, 0xD1, 0x66, 255);

    public bool Setup { get; set; }
    public bool Caught { get; set; }
    public bool Faded { get; set; }
    public bool CanBeClicked { get; set; }
    public bool GhostActive => Setup && !Caught;

    public void Spawn() { }
    public void FadeUpdate() { }
    public void Clicked() { }
    public bool CanCatch() => false;

    public string LocaleKey => "Benefactor";
    public string RoleName => "Benefactor";
    public string RoleDescription => "Entrega modificadores a la tripulación desde el más allá";
    public string RoleLongDescription =>
        "Completa tareas siendo fantasma para otorgar un modificador\n" +
        "aleatorio a un tripulante vivo. Nunca repites un modificador\n" +
        "que ya se haya entregado, salvo los que permitan varias copias.";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    /// <summary>
    ///     NUNCA se asigna como rol vivo al empezar la partida (estilo
    ///     Haunter/Spectre de TOU Mira): AfterlifeGhostRolePatch lo excluye del
    ///     pool inicial y solo el host lo otorga por RPC al final de una reunión
    ///     (ExileController.WrapUp → AfterlifeManager).
    /// </summary>
    public bool IsDraftable => false;

    public Color RoleColor => BenefactorColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Crewmate;
    public RoleAlignment RoleAlignment => RoleAlignment.CrewmateAfterlife;

    [HideFromIl2Cpp]
    public List<CustomButtonWikiDescription> Abilities { get; } = [];

    public CustomRoleConfiguration Configuration => new(this)
    {
        UseVanillaKillButton = false,

        // Icono PNG en lobby, chat, ajustes y notificaciones.
        IconTmp = MiraAPI.Utilities.Assets.TmpSpriteUtils.CreateSpriteAsset(
            TownofplusAssets.BenefactorIcon.LoadAsset(), "TownOfPlus.Role.Crewmate.Benefactor", 1.45f),

        // Logo de la lista de ajustes (mismo asset que IconTmp).
        Icon = TownofplusAssets.BenefactorIcon,

        // Banner de la página de ajustes del rol.
        OptionsScreenshot = BannersTop.Benefactor,

        // El contador (# DE ROL) y la probabilidad (%) se leen en
        // AfterlifeManager con GetAssignData. 0–15 jugadores.
        DefaultRoleCount = 1,
        MaxRoleCount = 15,
        DefaultChance = 50,
        CanModifyChance = true,

        HideSettings = false,
        ShowInFreeplay = true,
    };

    public override void Initialize(PlayerControl player)
    {
        RoleBehaviourStubs.Initialize(this, player);

        player.gameObject.layer = LayerMask.NameToLayer("Ghost");

        // El Benefactor debe verse como cualquier fantasma: invisible para los
        // vivos (lo resuelve la capa Ghost), pero VISIBLE para él mismo y para
        // los demás muertos/fantasmas. shouldAppearInvisible=true lo ocultaba
        // por completo (ni él veía su propio personaje ni sus animaciones);
        // BenefactorVisualPatch lo mantiene corregido en cada cliente.
        player.shouldAppearInvisible = false;

        try
        {
            if (player.Data?.Role != null)
            {
                player.Visible = true;
            }
        }
        catch
        {
            // TOU Mira parchea el setter de Visible y lanza NRE sin rol.
        }

        player.cosmetics.ToggleNameVisible(false);

        // Aviso corto de conversión (solo para el jugador convertido).
        if (player.AmOwner)
        {
            BenefactorManager.ReiniciarTareasLocales();

            try
            {
                Helpers.CreateAndShowNotification(
                    "<b>¡Ahora eres el Benefactor del más allá!</b>\n" +
                    "Completa tareas para entregar modificadores a la tripulación.",
                    Color.white, new Vector3(0f, 1f, -20f),
                    spr: TownofplusAssets.BenefactorIcon.LoadAsset());
            }
            catch
            {
                // Sin notificación no pasa nada.
            }
        }
    }

    public override void Deinitialize(PlayerControl targetPlayer)
    {
        RoleBehaviourStubs.Deinitialize(this, targetPlayer);

        targetPlayer.gameObject.layer = LayerMask.NameToLayer("Players");
        targetPlayer.shouldAppearInvisible = false;
        targetPlayer.cosmetics.ToggleNameVisible(true);

        // Al dejar de ser Benefactor, sus tareas ya no entregan premios.
        BenefactorManager.OlvidarTareasLocales(targetPlayer.PlayerId);
    }
}
