namespace NetEvolve.ForgeCMS.Admin.Content;

using Microsoft.AspNetCore.Components;

/// <summary>The custom DOM events of the admin; Razor finds them by the name of this class.</summary>
[EventHandler("onforgebody", typeof(BodyPartEventArgs), enableStopPropagation: false, enablePreventDefault: false)]
public static class EventHandlers;
