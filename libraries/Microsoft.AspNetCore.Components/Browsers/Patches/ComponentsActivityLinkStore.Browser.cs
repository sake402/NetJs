using Microsoft.AspNetCore.Components.RenderTree;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;

namespace Microsoft.AspNetCore.Components.Infrastructure;

using CategoryLink = Tuple<ActivityContext, KeyValuePair<string, object?>?>;

[NetJs.ForcePartial(typeof(ComponentsActivityLinkStore))]
internal partial class ComponentsActivityLinkStore_Partial
{
    [NetJs.MemberReplace]
    static  object GetActivityLinksStore(Renderer instance)
    {
        var existing = instance["$GetActivityLinksStore"];
        if (NetJs.Script.IsDefined(existing))
            return existing!;
        return instance["$GetActivityLinksStore"] = new Dictionary<string, CategoryLink>(StringComparer.OrdinalIgnoreCase);
    }
}
