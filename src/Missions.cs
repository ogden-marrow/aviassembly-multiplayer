using System.Linq;
using System.Text;

namespace AviassemblyMultiplayer
{
    /// <summary>The missions everyone in the shared save has taken on, for the multiplayer window.</summary>
    public static class Missions
    {
        public static string Describe()
        {
            var manager = Singleton<AirportManager>.Instance;
            if (manager == null) return "";
            var text = new StringBuilder();
            foreach (var airport in manager.airports.Where(a => !string.IsNullOrEmpty(a.id)))
            {
                var quest = airport.currentQuest;
                if (quest == null || !airport.questInitialized || quest.completed) continue;
                var title = Local(quest.questName);
                text.Append("<b>").Append(title.Length > 0 ? title : "Delivery").Append("</b>  <color=#737373>from ").Append(Name(airport)).Append("</color>\n");
                var steps = quest is ContainerQuest container ? container.childQuests : new System.Collections.Generic.List<Quest> { quest };
                foreach (var step in steps)
                {
                    if (!(step is DeliveryQuest d) || d.cargoType == null) continue;
                    text.Append(d.completed ? "   <color=#4caf50>done</color>  " : "   ")
                        .Append(d.amount).Append(' ').Append(Local(d.cargoType.GetCargoName()))
                        .Append(" to ").Append(Name(d.deliveryAirport)).Append('\n');
                }
            }
            return text.Length == 0 ? "" : "Missions in progress\n" + text.ToString().TrimEnd();
        }

        static string Name(Airport a) => a == null ? "?" : a.data != null && !string.IsNullOrEmpty(a.data.airportName) ? Local(a.data.airportName) : a.id;

        static string Local(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            try
            {
                var value = new LocalisedString(key).value;
                return string.IsNullOrEmpty(value) ? key : value;
            }
            catch { return key; }
        }
    }
}
