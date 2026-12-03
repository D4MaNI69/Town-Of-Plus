using System;
using Il2CppInterop.Runtime.Injection;
using Reactor.Utilities.Attributes;
using UnityEngine;

namespace TownOfPlus.Modules;

/// <summary>
///     Marcador del limo del Residuo. No simula nada: la cámara
///     (<see cref="FollowerCamera.SetTarget(MonoBehaviour)"/>) exige un
///     MonoBehaviour como objetivo, y el limo es un GameObject normal (NO un
///     PlayerControl). Toda la lógica la lleva <see cref="ResiduoManager"/>.
/// </summary>
[RegisterInIl2Cpp]
public sealed class ResiduoSlimeVisual(IntPtr cppPtr) : MonoBehaviour(cppPtr)
{
    public ResiduoSlimeVisual() : this(ClassInjector.DerivedConstructorPointer<ResiduoSlimeVisual>())
    {
        ClassInjector.DerivedConstructorBody(this);
    }
}
