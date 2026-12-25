# BaroForceTouch

**Pressure-sensitive touch for Unity on Android, using the barometer already inside the phone.**

Press the glass of a sealed phone and the air inside is squeezed a little. The barometer notices.
BaroForceTouch turns that into four force levels your game objects can react to. No extra hardware
and no native plugin.

**[Try the simulation on the website](https://jawsawn.github.io/BaroForceTouch/)**

To my knowledge, this is the first Unity package that turns barometer readings into pressure-sensitive
touch.

## Install

In Unity 6: **Window → Package Management → Package Manager → + → Install package from git URL**

```
https://github.com/jawsawn/BaroForceTouch.git
```

The package uses Unity's Input System. If Unity asks to enable it, say yes.

## Use it without code

1. Give an object a Collider (3D) or Collider2D.
2. **Add Component → Force Touch → Force Touch Target**
3. Connect its events in the Inspector, like a button's *On Click*:

| Event | When | Gives |
|---|---|---|
| On Press Start | a finger lands on the object | |
| On Pressure Changed | every new barometer sample | pressure in hPa |
| On Level Reached | the press gets harder than a new level | level 1–4 |
| On Released | the last finger lifts | highest level, 0–4 |

## Use it from code

```csharp
using BaroForceTouch;
using UnityEngine;

public class Jump : MonoBehaviour
{
    ForceTouch force;

    void OnEnable()
    {
        force = ForceTouch.EnsureInstance();
        force.LevelReached += OnLevel;
        force.Released += OnReleased;
    }

    void OnDisable()
    {
        force.LevelReached -= OnLevel;
        force.Released -= OnReleased;
    }

    void OnLevel(int level) => Debug.Log($"Level {level}");
    void OnReleased(PressResult press) => Debug.Log($"Peak {press.PeakHpa:0.00} hPa, level {press.PeakLevel}");

    void Update() => transform.localScale = Vector3.one * (1f + force.Current.PressureHpa);
}
```

## Calibrate for each phone

The same press gives a very different reading on another phone, so ask the player for three firm
presses in the middle of the screen:

```csharp
ForceTouch.EnsureInstance().CalibrateWithNextPresses(3);
```

The levels are scaled to those presses and saved on the phone. `IsCalibrating`, `CalibrationDone` and
`CalibrationPresses` let you show progress.

If a phone responds so weakly that its presses are not counted, lower **Noise Floor Hpa** and
**Min Calibration Press Hpa** on the Force Touch component.

## Which phones

It needs **Android, a barometer and a sealed (water-resistant) body**. I measured how phones respond
with a separate test app:

| Phone | Response to a press | Barometer rate |
|---|---|---|
| Galaxy S24 Ultra | strong | 25 Hz |
| Galaxy S24 FE | good | 12.5 Hz |
| Galaxy S8 Plus | very weak, needs lower limits | 10 Hz |
| Galaxy Note 5 (not sealed) | none | 5.6 Hz |

In the Editor, or on a phone without a barometer, pressure grows with the time you hold, so you can
build and test the game first. Turn this off with **Simulate Without Barometer**.

## Good to know

- **It is not a scale.** Readings are air pressure in hPa, not newtons.
- **Position matters.** The middle of the screen usually reads higher than the edges, and the package
  does not correct for that.
- **Long holds fade.** Air slowly leaks out, so the reading drops while you keep pressing. Turn on
  **Hold Peak** if only the hardest moment matters.
- **All fingers share one reading**, because the phone has one barometer.
- **Squeezing the phone, a case, wind or a lift** can change the reading.

## Samples

Import them from the package's **Samples** tab, add the script to an empty object and press Play.

- **Press To Jump**: one script. Press to squash the ball, let go to jump.
- **Bubble Wrap**: every bubble pops at its own force level.

## How it works

1. While nothing touches the screen, the resting air pressure is tracked with a slow average.
2. When a finger lands, that resting value is frozen. The pressure above it is the force reading.
3. The reading is compared with four cut-offs. Each level is reported once per press.
4. After release, samples are skipped for 150 ms, because the pressure dips as the glass springs back.

`PressureProcessor` holds all of this in plain C#, and the package includes its tests.

## Licence

[MIT](LICENSE.md) © 2026 jawsawn. Free to use, also in commercial games; keep the copyright notice.
