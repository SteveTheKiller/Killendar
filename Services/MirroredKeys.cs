using System.Windows;
using System.Windows.Input;

namespace Killendar.Services
{
    /// <summary>
    /// Left and Right for a handler that moves something across the layout: focus over a grid of days or
    /// swatches, out of a side flyout, the sidebar to a side. In a right-to-left interface the layout is
    /// mirrored, so the arrow that points left on screen means what Right means in code. WPF's own
    /// keyboard navigation does the same swap; a handler of our own has to ask for it. Keys named by time
    /// (previous and next, back and forward) keep their meaning and do not come through here.
    /// </summary>
    internal static class MirroredKeys
    {
        internal static Key Logical(Key key, FlowDirection flow) =>
            flow != FlowDirection.RightToLeft ? key : key switch
            {
                Key.Left => Key.Right,
                Key.Right => Key.Left,
                _ => key,
            };
    }
}
