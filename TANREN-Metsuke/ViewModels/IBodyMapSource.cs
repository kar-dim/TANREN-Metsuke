using System;

namespace TANREN_Metsuke.ViewModels;

// the data behind a body map, DataChanged tells the view to redraw the colors and the open panel
public interface IBodyMapSource
{
    event Action? DataChanged;
}
