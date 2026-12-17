// Empty declarations of the game classes the mod uses, so it can be compiled without the game.
// Names and types must match the game; nothing here is ever run or shipped.
using System.Collections.Generic;
using UnityEngine;

public class Singleton<T> : MonoBehaviour where T : MonoBehaviour { public static T Instance => null; }

public enum GameMode { Flying, Building }
public enum MapType { Forest, Desert, Snow, Flat, Hills, Ocean }

public class GameManager : Singleton<GameManager>
{
    public static GameMode gameMode;
    public static event System.Action flyModeLoaded { add { } remove { } }
    public string currentSaveFile;
    public bool inMenu;
    public GameModeData gameModeData;
    public bool Loading => false;
    public void StartGame() { }
}
public class GameModeData : MonoBehaviour { public bool disableAirports; public MapType mapType; }
public class AutoSave : MonoBehaviour { public void SetAutoSaveName() { } }
public class PersistentStorage : Singleton<PersistentStorage>
{
    public AutoSave autoSave;
    public string SaveFilePath => null;
    public static void CreateSaveFolder() { }
    public void Save(string saveFileName) { }
}

public class MainMenu : MonoBehaviour { public GameObject mainMenu; }
public class MenuDialog : Singleton<MenuDialog> { public GameObject menuDialog; }
public class QuestAdditionUI : Singleton<QuestAdditionUI> { public bool IsOpen() => false; }
public class FlightWarning : MonoBehaviour { }
public class FlightWarningManager : Singleton<FlightWarningManager> { public FlightWarning flightWarning; }
public class PhotoModeManager : MonoBehaviour { public Canvas regularCanvas; }
public class TextLocaliserUI : MonoBehaviour { }
public struct LocalisedString { public LocalisedString(string key) { } public string value => null; }
public class Map : Singleton<Map>
{
    public RectTransform mapTransform;
    public Transform playerIcon;
    public float playerIconPadding;
    public Vector2 GetInterpolator(Vector3 worldPosition) => default;
}
public class HighlightInstance { }
public class AiportHighlighterManager : Singleton<AiportHighlighterManager> { public static void RemoveHighlightInstance(HighlightInstance instance) { } }

public class PlaneContainer : Singleton<PlaneContainer> { public bool FlightModeInitialized => false; public Vector3 Forward => default; }
public class PlaneController : MonoBehaviour { public bool Exploded => false; }
public class PartPrefabs : MonoBehaviour { public static List<GameObject> GetAllPrefabs() => null; }
public class PartExploder : Singleton<PartExploder> { public GameObject explosionParticlePrefab; }
public class BuildingPart : MonoBehaviour { public string partName; public Color currentColor; }
public abstract class PlanePart : MonoBehaviour { }
public class Engine : PlanePart { public float currentThrottle => 0f; }
public class EngineParticle : MonoBehaviour { }
public class PropellerVisual : MonoBehaviour { public Transform propeller; public float propSpeed; }
public class PaintableRenderer : MonoBehaviour { public int paintableMaterialIndex; }
public struct ProceduralFuselageSide { public Vector2 radius; public Vector4 roundness; public Vector3 lengthOffset; public float hallowness; }
public struct ProceduralFuselageTransform { public ProceduralFuselageSide side1, side2; }
public class ProceduralFuselage : MonoBehaviour { public ProceduralFuselageTransform appliedTransform; }
public class ProceduralFuselageMesh : MonoBehaviour
{
    public void Init() { }
    public void UpdateMesh(ProceduralFuselageTransform transform) { }
    public void UpdateBounds() { }
}

public class MoneyManager : Singleton<MoneyManager> { public float money; }
public class ResearchManager : Singleton<ResearchManager>
{
    public int researchPoints, advancedResearchPoints;
    public List<BuildingPart> unlockedParts;
    public BuildingPart FindPart(string name) => null;
    public ResearchCost GetResearchCost(GameObject part) => default;
}
public struct ResearchCost { public int scrap, advancedScrap; }
public class FogOfWar : Singleton<FogOfWar> { public Texture GetFogOfWarTexture() => null; }
public class ScrapSpawner : Singleton<ScrapSpawner> { }
public class FireManager : Singleton<FireManager> { }
public class Fire : MonoBehaviour { public float health; public void Extinguish(float amount) { } }
public class ContinentType : ScriptableObject { }
public class ContinentData { public ContinentType continentType; }
public class ContinentManager : Singleton<ContinentManager> { public List<ContinentData> continents; public ContinentData GetClosestContinent(Vector3 worldPos) => null; }

public class CargoType : ScriptableObject { public string GetCargoName() => null; }
public class AirportData : ScriptableObject { public string airportName; }
public class AirportManager : Singleton<AirportManager> { public List<Airport> airports; public CargoType CargoTypeFromName(string name) => null; }
public class Airport { public string id; public AirportData data; public Quest currentQuest; public List<Quest> allQuests; public bool questInitialized; }
public class QuestGenerator : Singleton<QuestGenerator> { }
public abstract class Quest { public string questID, questName; public Airport questGiver; public float reward; public Quest followupQuest; public bool completed; }
public class DeliveryQuest : Quest { public Airport deliveryAirport; public CargoType cargoType; public int amount; }
public class ContainerQuest : Quest { public List<Quest> childQuests; }

public class PlaneStorage : Singleton<PlaneStorage> { public System.IO.MemoryStream SaveToStream() => null; public void LoadFromStream(System.IO.MemoryStream stream, int version) { } }
public class BuildingCamera : Singleton<BuildingCamera> { public void UpdateOrigin(bool instantant) { } }
