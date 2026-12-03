using System;
using Il2CppInterop.Runtime.Attributes;
using MiraAPI.Patches.Stubs;
using MiraAPI.Roles;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Utilities;
using TownOfUs.Modules;
using TownOfUs.Modules.Wiki;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Roles.Crewmate.CrewmateInvestigative;

/// <summary>
///     ANALISTA — tripulante investigativo.
///     En reunión usa <b>Indagar</b> sobre cualquier jugador vivo para revelar
///     su código de 10 caracteres (A-Z / 0-9). El código queda oculto bajo un
///     PNG que cubre solo el nombre y solo lo ve el Analista.
///     El primer Indagar de cada reunión es gratis; los siguientes tienen un
///     riesgo creciente de matar al Analista por misguess:
///     2.º 35 %, 3.º 50 %, 4.º 70 %, 5.º 85 %, 6.º+ 100 %.
///     Los códigos se generan una sola vez por jugador y son persistentes
///     durante toda la partida; en reuniones siguientes el Analista sigue
///     viendo los códigos de los jugadores que ya indagó.
/// </summary>
public sealed class AnalistaRole(IntPtr cppPtr)
    : CrewmateRole(cppPtr), ITownOfUsRole, IWikiDiscoverable
{
    /// <summary>Color azul del Analista (#089BDC).</summary>
    public static readonly Color32 AnalistaColor = new(8, 155, 220, 255);

    public string LocaleKey => "Analista";
    public string RoleName => "Analista";
    public string RoleDescription => "Indaga jugadores y revela sus códigos";
    public string RoleLongDescription =>
        "En reunión usa Indagar sobre un jugador para revelar su código de 10 caracteres.\n" +
        "El primer uso de cada reunión es gratis; los siguientes pueden matarte.\n" +
        "Solo tú ves los códigos y recuerdas a quién ya indagaste.";

    public string GetAdvancedDescription() =>
        RoleLongDescription + MiscUtils.AppendOptionsText(GetType());

    public Color RoleColor => AnalistaColor;
    public ModdedRoleTeams Team => ModdedRoleTeams.Crewmate;
    public RoleAlignment RoleAlignment => RoleAlignment.CrewmateInvestigative;

    [HideFromIl2Cpp]
    public List<CustomButtonWikiDescription> Abilities { get; } =
    [
        new("Indagar",
            "En reunión revela el código de un jugador. El primer uso de cada " +
            "reunión es gratis; después el riesgo de morir por misguess aumenta.",
            SpritesAnalista.BotonIndagarAsset),
    ];

    private MeetingMenu? _meetingMenu;

    public CustomRoleConfiguration Configuration => new(this)
    {
        UseVanillaKillButton = false,

        // Ícono PNG en lobby, chat y ajustes (o procedural si falta el PNG).
        IconTmp = TmpSpriteUtils.CreateSpriteAsset(
            SpritesAnalista.IconoRolAsset.LoadAsset(), "TownOfPlus.Role.Crewmate.Analista", 1.45f),

        Icon = SpritesAnalista.IconoRolAsset,

        // Banner de la pagina de ajustes del rol.
        OptionsScreenshot = BannersTop.Analista,

        // CANTIDAD: 0–15 (slider vanilla; 0 = desactivado).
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
        AnalistaManager.AlInicializarAnalista(player);

        // Mismo patrón que el Profesor: botón de reunión tipo CLICK, un solo
        // sprite y el Click valida/indaga.
        if (Player.AmOwner)
        {
            _meetingMenu = new MeetingMenu(
                this,
                Click,
                "Indagar",
                MeetingAbilityType.Click,
                SpritesAnalista.BotonIndagarAsset,
                null!,
                IsExempt)
            {
                Position = new Vector3(-0.35f, 0f, -3f)
            };
        }
    }

    public override void OnMeetingStart()
    {
        RoleBehaviourStubs.OnMeetingStart(this);
        AnalistaManager.AlIniciarReunion();

        if (!Player.AmOwner)
        {
            return;
        }

        var meeting = MeetingHud.Instance;
        if (meeting == null)
        {
            return;
        }

        _meetingMenu?.GenButtons(meeting, !Player.HasDied());
        HacerBotonIndagarPequeno();
    }

    /// <summary>
    ///     Escala el botón Indagar al 60 %, igual que el botón Reentrenar del
    ///     Profesor, para que no se vea gigante en la reunión.
    /// </summary>
    private void HacerBotonIndagarPequeno()
    {
        if (_meetingMenu?.Buttons == null)
        {
            return;
        }

        foreach (var go in _meetingMenu.Buttons.Values)
        {
            if (go == null)
            {
                continue;
            }

            go.transform.localScale *= 0.6f;

            // El texto no se re-escala (mantener legible).
            var label = go.transform.Find("Label");
            if (label != null)
            {
                label.localScale = Vector3.one;
            }
        }
    }

    public override void OnVotingComplete()
    {
        RoleBehaviourStubs.OnVotingComplete(this);
        if (Player.AmOwner)
        {
            _meetingMenu?.HideButtons();
        }
    }

    public override void Deinitialize(PlayerControl targetPlayer)
    {
        RoleBehaviourStubs.Deinitialize(this, targetPlayer);
        if (targetPlayer.AmOwner)
        {
            _meetingMenu?.Dispose();
            _meetingMenu = null;
        }
    }

    /// <summary>
    ///     Exención: el botón NO aparece sobre ese votearea cuando el jugador
    ///     está muerto/desconectado o cuando el Analista ya lo indagó.
    /// </summary>
    private bool IsExempt(PlayerVoteArea voteArea)
    {
        // Nunca se puede indagar a sí mismo: sin botón en su propio panel.
        if (voteArea.PlayerId == Player.PlayerId)
        {
            return true;
        }

        var target = GameData.Instance?.GetPlayerById(voteArea.PlayerId)?.Object;
        if (target == null || target.Data == null || target.Data.Disconnected || target.Data.IsDead)
        {
            return true;
        }

        if (AnalistaManager.YaIndagado(Player.PlayerId, voteArea.PlayerId))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Click sobre el votearea del objetivo: pide al host resolver la
    ///     indagación (código + tirada de riesgo).
    /// </summary>
    public void Click(PlayerVoteArea voteArea, MeetingHud __)
    {
        if (!Player.AmOwner || voteArea == null)
        {
            return;
        }

        // Regla global: en DISCUSIÓN los botones de habilidad están bloqueados
        // (se usan en la fase de VOTACIÓN, como el Reentrenar del Profesor).
        if (AnalistaManager.DiscusionActiva)
        {
            return;
        }

        if (IsExempt(voteArea))
        {
            return;
        }

        AnalistaManager.SolicitarIndagar(Player, voteArea.PlayerId);
    }
}
