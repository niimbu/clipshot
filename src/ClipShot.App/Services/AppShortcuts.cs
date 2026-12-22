using System.Windows.Input;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipShot.Services;

internal enum ShortcutId
{
    RegionCapture,
    FullScreenCapture,
    Record,
    OverlayCancel,
    OverlayConstrain,
    OverlayFullPage,
    EditorCopy,
    EditorClose,
    EditorCancelText,
    EditorUndo,
    EditorRedo,
    EditorRedoAlternate,
    EditorDelete,
    EditorConstrain,
    UpdateClose
}

internal readonly record struct ShortcutChord(Key Key, ModifierKeys Modifiers)
{
    public bool IsEmpty => Key == Key.None;
}

/// <summary>
/// Remappable VelvetShot shortcuts: defaults, display, matching, and conflict rules.
/// </summary>
internal static class AppShortcuts
{
    public static readonly ShortcutId[] All =
    [
        ShortcutId.RegionCapture,
        ShortcutId.FullScreenCapture,
        ShortcutId.Record,
        ShortcutId.OverlayCancel,
        ShortcutId.OverlayConstrain,
        ShortcutId.OverlayFullPage,
        ShortcutId.EditorCopy,
        ShortcutId.EditorClose,
        ShortcutId.EditorCancelText,
        ShortcutId.EditorUndo,
        ShortcutId.EditorRedo,
        ShortcutId.EditorRedoAlternate,
        ShortcutId.EditorDelete,
        ShortcutId.EditorConstrain,
        ShortcutId.UpdateClose
    ];

    public static bool IsHold(ShortcutId id) =>
        id is ShortcutId.OverlayConstrain or ShortcutId.EditorConstrain;

    public static bool IsGlobal(ShortcutId id) =>
        id is ShortcutId.RegionCapture or ShortcutId.FullScreenCapture or ShortcutId.Record
            or ShortcutId.OverlayFullPage;

    public static string DisplayName(ShortcutId id) => id switch
    {
        ShortcutId.RegionCapture => "Region capture",
        ShortcutId.FullScreenCapture => "Full-screen capture",
        ShortcutId.Record => "Recording",
        ShortcutId.OverlayCancel => "Cancel region",
        ShortcutId.OverlayConstrain => "Square region",
        ShortcutId.OverlayFullPage => "Full page capture",
        ShortcutId.EditorCopy => "Copy and close",
        ShortcutId.EditorClose => "Close editor",
        ShortcutId.EditorCancelText => "Cancel text label",
        ShortcutId.EditorUndo => "Undo",
        ShortcutId.EditorRedo => "Redo",
        ShortcutId.EditorRedoAlternate => "Redo (alternate)",
        ShortcutId.EditorDelete => "Delete",
        ShortcutId.EditorConstrain => "Constrain drawing",
        ShortcutId.UpdateClose => "Close update dialog",
        _ => id.ToString()
    };

    public static ShortcutChord Default(ShortcutId id) => id switch
    {
        ShortcutId.RegionCapture => new(Key.PrintScreen, ModifierKeys.None),
        ShortcutId.FullScreenCapture => new(Key.D1, ModifierKeys.Control | ModifierKeys.Shift),
        ShortcutId.Record => new(Key.R, ModifierKeys.Control | ModifierKeys.Shift),
        ShortcutId.OverlayCancel => new(Key.Escape, ModifierKeys.None),
        ShortcutId.OverlayConstrain => new(Key.LeftShift, ModifierKeys.None),
        ShortcutId.OverlayFullPage => new(Key.F, ModifierKeys.None),
        ShortcutId.EditorCopy => new(Key.Space, ModifierKeys.None),
        ShortcutId.EditorClose => new(Key.Escape, ModifierKeys.None),
        ShortcutId.EditorCancelText => new(Key.Escape, ModifierKeys.None),
        ShortcutId.EditorUndo => new(Key.Z, ModifierKeys.Control),
        ShortcutId.EditorRedo => new(Key.Y, ModifierKeys.Control),
        ShortcutId.EditorRedoAlternate => new(Key.Z, ModifierKeys.Control | ModifierKeys.Shift),
        ShortcutId.EditorDelete => new(Key.Delete, ModifierKeys.None),
        ShortcutId.EditorConstrain => new(Key.LeftShift, ModifierKeys.None),
        ShortcutId.UpdateClose => new(Key.Escape, ModifierKeys.None),
        _ => new(Key.None, ModifierKeys.None)
    };

    public static ShortcutChord Get(AppSettings settings, ShortcutId id)
    {
        var (keyName, modifiers) = Read(settings, id);
        if (!TryParseKey(keyName, out var key))
            return Default(id);

        if (IsHold(id))
            return new(NormalizeHoldKey(key), ModifierKeys.None);

        return new(key, (ModifierKeys)(modifiers & 0x0F));
    }

    public static void Set(AppSettings settings, ShortcutId id, ShortcutChord chord)
    {
        var key = IsHold(id) ? NormalizeHoldKey(chord.Key) : chord.Key;
        var modifiers = IsHold(id) ? 0 : (int)chord.Modifiers;
        Write(settings, id, key.ToString(), modifiers);
    }

    public static void Reset(AppSettings settings)
    {
        foreach (var id in All)
            Set(settings, id, Default(id));
    }

    public static void Sanitize(AppSettings settings)
    {
        foreach (var id in All)
        {
            var chord = Get(settings, id);
            if (!IsValid(id, chord))
                chord = Default(id);
            Set(settings, id, chord);
        }
    }

    public static bool IsValid(ShortcutId id, ShortcutChord chord)
    {
        if (chord.Key is Key.None or Key.Tab)
            return false;

        if (IsHold(id))
            return IsHoldKey(chord.Key);

        if (IsModifierKey(chord.Key) || chord.Key == Key.Escape && IsGlobal(id))
            return false;

        if (id == ShortcutId.EditorCancelText && IsTextEditingKey(chord.Key, chord.Modifiers))
            return false;

        if (id == ShortcutId.OverlayFullPage && chord.Key == Key.Return && chord.Modifiers == ModifierKeys.None)
            return false;

        return true;
    }

    public static string? FindConflict(AppSettings settings)
    {
        foreach (var (left, right) in ConflictPairs)
        {
            if (Conflicts(settings, left, right))
                return $"{DisplayName(left)} and {DisplayName(right)} need different shortcuts.";
        }

        return null;
    }

    public static string? ConflictFor(AppSettings settings, ShortcutId changed)
    {
        foreach (var (left, right) in ConflictPairs)
        {
            if (left != changed && right != changed)
                continue;
            if (Conflicts(settings, left, right))
            {
                var other = left == changed ? right : left;
                return $"{DisplayName(changed)} cannot use the same keys as {DisplayName(other)}.";
            }
        }

        return null;
    }

    public static bool Matches(KeyEventArgs e, ShortcutChord chord)
    {
        if (chord.IsEmpty)
            return false;

        var key = EventKey(e);
        return key == chord.Key && Keyboard.Modifiers == chord.Modifiers;
    }

    public static bool MatchesCopy(KeyEventArgs e, ShortcutChord chord)
    {
        if (chord.IsEmpty)
            return false;

        var key = EventKey(e);
        if (key != chord.Key)
            return false;

        // Default Space keeps the 1.1.3 rule: copy unless Alt is held.
        if (chord.Key == Key.Space && chord.Modifiers == ModifierKeys.None)
            return (Keyboard.Modifiers & ModifierKeys.Alt) != ModifierKeys.Alt;

        return Keyboard.Modifiers == chord.Modifiers;
    }

    public static bool IsHoldDown(ShortcutChord chord)
    {
        var key = NormalizeHoldKey(chord.Key);
        return key switch
        {
            Key.LeftShift => Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift),
            Key.LeftCtrl => Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl),
            Key.LeftAlt => Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt),
            Key.LWin => Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin),
            _ => key != Key.None && Keyboard.IsKeyDown(key)
        };
    }

    public static bool IsChordKeyDown(ShortcutChord chord) =>
        chord.Key != Key.None && Keyboard.IsKeyDown(chord.Key);

    public static Key EventKey(KeyEventArgs e) =>
        e.Key == Key.System ? e.SystemKey : e.Key;

    public static string Format(ShortcutChord chord, bool hold = false)
    {
        if (hold)
            return FormatHold(chord.Key);

        var parts = new List<string>();
        if (chord.Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (chord.Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (chord.Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (chord.Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(FormatKey(chord.Key));
        return string.Join(" + ", parts);
    }

    public static string Format(AppSettings settings, ShortcutId id) =>
        Format(Get(settings, id), IsHold(id));

    public static bool TryCapturePress(KeyEventArgs e, out ShortcutChord chord)
    {
        chord = default;
        var key = EventKey(e);
        if (key is Key.Tab or Key.Escape)
            return false;

        e.Handled = true;
        if (key is Key.None || IsModifierKey(key))
            return false;

        chord = new(key, Keyboard.Modifiers);
        return true;
    }

    public static bool TryCaptureHold(KeyEventArgs e, out ShortcutChord chord)
    {
        chord = default;
        var key = EventKey(e);
        if (key is Key.Tab or Key.Escape)
            return false;

        e.Handled = true;
        if (key is Key.None || !IsHoldKey(key))
            return false;

        chord = new(NormalizeHoldKey(key), ModifierKeys.None);
        return true;
    }

    public static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    private static readonly (ShortcutId Left, ShortcutId Right)[] ConflictPairs =
    [
        (ShortcutId.RegionCapture, ShortcutId.FullScreenCapture),
        (ShortcutId.RegionCapture, ShortcutId.Record),
        (ShortcutId.FullScreenCapture, ShortcutId.Record),
        (ShortcutId.RegionCapture, ShortcutId.OverlayCancel),
        (ShortcutId.FullScreenCapture, ShortcutId.OverlayCancel),
        (ShortcutId.Record, ShortcutId.OverlayCancel),
        (ShortcutId.RegionCapture, ShortcutId.EditorCopy),
        (ShortcutId.RegionCapture, ShortcutId.EditorClose),
        (ShortcutId.RegionCapture, ShortcutId.EditorUndo),
        (ShortcutId.RegionCapture, ShortcutId.EditorRedo),
        (ShortcutId.RegionCapture, ShortcutId.EditorRedoAlternate),
        (ShortcutId.RegionCapture, ShortcutId.EditorDelete),
        (ShortcutId.FullScreenCapture, ShortcutId.EditorCopy),
        (ShortcutId.FullScreenCapture, ShortcutId.EditorClose),
        (ShortcutId.FullScreenCapture, ShortcutId.EditorUndo),
        (ShortcutId.FullScreenCapture, ShortcutId.EditorRedo),
        (ShortcutId.FullScreenCapture, ShortcutId.EditorRedoAlternate),
        (ShortcutId.FullScreenCapture, ShortcutId.EditorDelete),
        (ShortcutId.Record, ShortcutId.EditorCopy),
        (ShortcutId.Record, ShortcutId.EditorClose),
        (ShortcutId.Record, ShortcutId.EditorUndo),
        (ShortcutId.Record, ShortcutId.EditorRedo),
        (ShortcutId.Record, ShortcutId.EditorRedoAlternate),
        (ShortcutId.Record, ShortcutId.EditorDelete),
        (ShortcutId.OverlayCancel, ShortcutId.OverlayConstrain),
        (ShortcutId.OverlayCancel, ShortcutId.OverlayFullPage),
        (ShortcutId.OverlayConstrain, ShortcutId.OverlayFullPage),
        (ShortcutId.RegionCapture, ShortcutId.OverlayFullPage),
        (ShortcutId.FullScreenCapture, ShortcutId.OverlayFullPage),
        (ShortcutId.Record, ShortcutId.OverlayFullPage),
        (ShortcutId.EditorCopy, ShortcutId.EditorClose),
        (ShortcutId.EditorCopy, ShortcutId.EditorUndo),
        (ShortcutId.EditorCopy, ShortcutId.EditorRedo),
        (ShortcutId.EditorCopy, ShortcutId.EditorRedoAlternate),
        (ShortcutId.EditorCopy, ShortcutId.EditorDelete),
        (ShortcutId.EditorClose, ShortcutId.EditorUndo),
        (ShortcutId.EditorClose, ShortcutId.EditorRedo),
        (ShortcutId.EditorClose, ShortcutId.EditorRedoAlternate),
        (ShortcutId.EditorClose, ShortcutId.EditorDelete),
        (ShortcutId.EditorUndo, ShortcutId.EditorRedo),
        (ShortcutId.EditorUndo, ShortcutId.EditorRedoAlternate),
        (ShortcutId.EditorUndo, ShortcutId.EditorDelete),
        (ShortcutId.EditorRedo, ShortcutId.EditorRedoAlternate),
        (ShortcutId.EditorRedo, ShortcutId.EditorDelete),
        (ShortcutId.EditorRedoAlternate, ShortcutId.EditorDelete),
        (ShortcutId.EditorConstrain, ShortcutId.EditorCopy),
        (ShortcutId.EditorConstrain, ShortcutId.EditorClose),
        (ShortcutId.EditorConstrain, ShortcutId.EditorUndo),
        (ShortcutId.EditorConstrain, ShortcutId.EditorRedo),
        (ShortcutId.EditorConstrain, ShortcutId.EditorRedoAlternate),
        (ShortcutId.EditorConstrain, ShortcutId.EditorDelete)
    ];

    private static bool Conflicts(AppSettings settings, ShortcutId left, ShortcutId right)
    {
        var a = Get(settings, left);
        var b = Get(settings, right);

        if (IsHold(left) || IsHold(right))
        {
            var hold = IsHold(left) ? a : b;
            var press = IsHold(left) ? b : a;
            return HoldConflictsWithPress(hold, press);
        }

        return ChordsEqual(a, b);
    }

    private static bool HoldConflictsWithPress(ShortcutChord hold, ShortcutChord press)
    {
        var holdKey = NormalizeHoldKey(hold.Key);
        if (press.Modifiers != ModifierKeys.None)
        {
            // A hold-to-constrain modifier is part of chords such as Ctrl+Z.
            return holdKey switch
            {
                Key.LeftShift => press.Modifiers.HasFlag(ModifierKeys.Shift) && press.Key == Key.LeftShift,
                Key.LeftCtrl => press.Modifiers.HasFlag(ModifierKeys.Control) && press.Key == Key.LeftCtrl,
                Key.LeftAlt => press.Modifiers.HasFlag(ModifierKeys.Alt) && press.Key == Key.LeftAlt,
                Key.LWin => press.Modifiers.HasFlag(ModifierKeys.Windows) && press.Key == Key.LWin,
                _ => false
            };
        }

        if (press.Key == holdKey)
            return true;

        return holdKey switch
        {
            Key.LeftShift => press.Key is Key.LeftShift or Key.RightShift,
            Key.LeftCtrl => press.Key is Key.LeftCtrl or Key.RightCtrl,
            Key.LeftAlt => press.Key is Key.LeftAlt or Key.RightAlt,
            Key.LWin => press.Key is Key.LWin or Key.RWin,
            _ => false
        };
    }

    private static bool ChordsEqual(ShortcutChord left, ShortcutChord right) =>
        left.Key == right.Key && left.Modifiers == right.Modifiers;

    private static bool IsHoldKey(Key key) =>
        key is not (Key.None or Key.Tab or Key.Escape);

    private static Key NormalizeHoldKey(Key key) => key switch
    {
        Key.RightShift => Key.LeftShift,
        Key.RightCtrl => Key.LeftCtrl,
        Key.RightAlt => Key.LeftAlt,
        Key.RWin => Key.LWin,
        _ => key
    };

    private static bool IsTextEditingKey(Key key, ModifierKeys modifiers)
    {
        if (modifiers.HasFlag(ModifierKeys.Control) &&
            key is Key.A or Key.C or Key.V or Key.X or Key.Z or Key.Y)
            return true;

        if (key is Key.Back or Key.Delete or Key.Return or Key.Space or Key.Tab
            or Key.Left or Key.Right or Key.Up or Key.Down
            or Key.Home or Key.End or Key.Prior or Key.Next)
            return true;

        // Unmodified typing keys must stay available in the text field.
        return modifiers == ModifierKeys.None && !IsModifierKey(key) && key != Key.Escape;
    }

    private static bool TryParseKey(string? keyName, out Key key)
    {
        key = Key.None;
        return !string.IsNullOrWhiteSpace(keyName) &&
               Enum.TryParse(keyName, out key) &&
               key != Key.None;
    }

    private static string FormatHold(Key key) => NormalizeHoldKey(key) switch
    {
        Key.LeftShift => "Shift",
        Key.LeftCtrl => "Ctrl",
        Key.LeftAlt => "Alt",
        Key.LWin => "Win",
        var other => FormatKey(other)
    };

    private static string FormatKey(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9)
            return ((char)('0' + ((int)key - (int)Key.D0))).ToString();

        if (key >= Key.NumPad0 && key <= Key.NumPad9)
            return "Num " + ((int)key - (int)Key.NumPad0);

        return key switch
        {
            Key.PrintScreen => "PrtScn",
            Key.Return => "Enter",
            Key.Escape => "Esc",
            Key.Back => "Backspace",
            Key.Capital => "Caps Lock",
            Key.Prior => "Page Up",
            Key.Next => "Page Down",
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.Space => "Space",
            Key.LeftShift or Key.RightShift => "Shift",
            Key.LeftCtrl or Key.RightCtrl => "Ctrl",
            Key.LeftAlt or Key.RightAlt => "Alt",
            _ => key.ToString()
        };
    }

    private static (string Key, int Modifiers) Read(AppSettings settings, ShortcutId id) => id switch
    {
        ShortcutId.RegionCapture => (settings.RegionKey, settings.RegionModifiers),
        ShortcutId.FullScreenCapture => (settings.FullScreenKey, settings.FullScreenModifiers),
        ShortcutId.Record => (settings.RecordKey, settings.RecordModifiers),
        ShortcutId.OverlayCancel => (settings.OverlayCancelKey, settings.OverlayCancelModifiers),
        ShortcutId.OverlayConstrain => (settings.OverlayConstrainKey, 0),
        ShortcutId.OverlayFullPage => (settings.OverlayFullPageKey, settings.OverlayFullPageModifiers),
        ShortcutId.EditorCopy => (settings.EditorCopyKey, settings.EditorCopyModifiers),
        ShortcutId.EditorClose => (settings.EditorCloseKey, settings.EditorCloseModifiers),
        ShortcutId.EditorCancelText => (settings.EditorCancelTextKey, settings.EditorCancelTextModifiers),
        ShortcutId.EditorUndo => (settings.EditorUndoKey, settings.EditorUndoModifiers),
        ShortcutId.EditorRedo => (settings.EditorRedoKey, settings.EditorRedoModifiers),
        ShortcutId.EditorRedoAlternate => (settings.EditorRedoAlternateKey, settings.EditorRedoAlternateModifiers),
        ShortcutId.EditorDelete => (settings.EditorDeleteKey, settings.EditorDeleteModifiers),
        ShortcutId.EditorConstrain => (settings.EditorConstrainKey, 0),
        ShortcutId.UpdateClose => (settings.UpdateCloseKey, settings.UpdateCloseModifiers),
        _ => ("None", 0)
    };

    private static void Write(AppSettings settings, ShortcutId id, string key, int modifiers)
    {
        switch (id)
        {
            case ShortcutId.RegionCapture:
                settings.RegionKey = key;
                settings.RegionModifiers = modifiers;
                break;
            case ShortcutId.FullScreenCapture:
                settings.FullScreenKey = key;
                settings.FullScreenModifiers = modifiers;
                break;
            case ShortcutId.Record:
                settings.RecordKey = key;
                settings.RecordModifiers = modifiers;
                break;
            case ShortcutId.OverlayCancel:
                settings.OverlayCancelKey = key;
                settings.OverlayCancelModifiers = modifiers;
                break;
            case ShortcutId.OverlayConstrain:
                settings.OverlayConstrainKey = key;
                break;
            case ShortcutId.OverlayFullPage:
                settings.OverlayFullPageKey = key;
                settings.OverlayFullPageModifiers = modifiers;
                break;
            case ShortcutId.EditorCopy:
                settings.EditorCopyKey = key;
                settings.EditorCopyModifiers = modifiers;
                break;
            case ShortcutId.EditorClose:
                settings.EditorCloseKey = key;
                settings.EditorCloseModifiers = modifiers;
                break;
            case ShortcutId.EditorCancelText:
                settings.EditorCancelTextKey = key;
                settings.EditorCancelTextModifiers = modifiers;
                break;
            case ShortcutId.EditorUndo:
                settings.EditorUndoKey = key;
                settings.EditorUndoModifiers = modifiers;
                break;
            case ShortcutId.EditorRedo:
                settings.EditorRedoKey = key;
                settings.EditorRedoModifiers = modifiers;
                break;
            case ShortcutId.EditorRedoAlternate:
                settings.EditorRedoAlternateKey = key;
                settings.EditorRedoAlternateModifiers = modifiers;
                break;
            case ShortcutId.EditorDelete:
                settings.EditorDeleteKey = key;
                settings.EditorDeleteModifiers = modifiers;
                break;
            case ShortcutId.EditorConstrain:
                settings.EditorConstrainKey = key;
                break;
            case ShortcutId.UpdateClose:
                settings.UpdateCloseKey = key;
                settings.UpdateCloseModifiers = modifiers;
                break;
        }
    }
}
