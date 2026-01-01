global using static AutoStartMission.Logger;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ModLoader.Framework;
using ModLoader.Framework.Attributes;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using Valve.Newtonsoft.Json;
using Valve.Newtonsoft.Json.Serialization;

namespace AutoStartMission;

[ItemId("danku.autostartmission")] // Harmony ID for your mod, make sure this is unique
public class Main : VtolMod
{
    public string ModFolder;
    private Settings _settings;

    private Rect _windowRect = new Rect(20,200, 320, 640);
    
    private bool _showWindow = true;

    private bool _pilotsLoaded;

    private bool _pilotDropDown;
    private Vector2 _pilotDropDownPosition;
    
    private bool _vehicleDropDown;
    private Vector2 _vehicleDropDownPosition;
    
    private bool _campaignDropDown;
    private Vector2 _campaignDropDownPosition;
    
    private bool _scenarioDropDown;
    private Vector2 _scenarioDropDownPosition;

    private IEnumerator Start()
    {
        ModFolder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        Log($"Awake at {ModFolder}");

        LoadSettings();

        while (true)
        {
            var scene = SceneManager.GetActiveScene();
            if (!_settings.waitForMainMenu && (scene.buildIndex == 0 || scene.buildIndex == 1))
            {
                if (_settings.autoLoad)
                {
                    AutoLoadScenario(_settings.skipConfigurator);
                }
                yield break;
            }

            if (_settings.waitForMainMenu && (scene.buildIndex == 2))
            {
                if (_settings.autoLoad)
                {
                    AutoLoadScenario(_settings.skipConfigurator);
                }
                yield break;
            }
            yield return null;
        }
    }

    public override void UnLoad()
    {
        
    }

    private void AutoLoadScenario(bool skipConfigurator = false)
    {
        PilotSaveManager.LoadPilotsFromFile();
        
        if (PilotSaveManager.pilots == null || !PilotSaveManager.pilots.TryGetValue(_settings.pilotName, out var pilot))
        {
            LogError($"Pilot {_settings.pilotName} was not found");
            return;
        }
        
        PilotSaveManager.current = pilot;
        
        if (VTResources.finalPVList.All(pv => pv.vehicleName != _settings.vehicleName))
        {
            LogError($"Could not find vehicle {_settings.vehicleName}");
            return;
        }
        var vehicle = VTResources.finalPVList.FirstOrDefault(pv => pv.vehicleName == _settings.vehicleName);
        PilotSaveManager.currentVehicle = vehicle;

        VTResources.LoadAllCustomCampaignsLOD();
        
        var campaign = GetCampaign(_settings.campaignId, _settings.vehicleName);
        if (campaign == null)
        {
            LogError($"Could not find campaign {_settings.campaignId}");
            return;
        }

        var scenario = campaign.GetScenario(_settings.scenarioId);
        if (scenario == null)
        {
            LogError($"Could not find scenario {_settings.scenarioId}");
            return;
        }

        /*var vtc = campaign.LoadCampaign(scenario).ToIngameCampaign();
        PilotSaveManager.currentCampaign = vtc;
        PilotSaveManager.currentCampaign.lodInfo = campaign;
        PilotSaveManager.currentScenario = vtc.GetScenario(scenario.scenarioID);*/
        
        var vtc = CampaignSelector.LoadCampaign(campaign, scenario);
        if (vtc == null)
        {
            LogError($"Could not load campaign {_settings.campaignId}");
            return;
        }

        var vts = vtc.GetScenario(scenario.scenarioID);
        if (vts == null)
        {
            LogError($"Could not load scenario {_settings.scenarioId}");
            return;
        }

        if (vts.equipConfigurable)
        {
            if (skipConfigurator)
            {
                var campaignSave = PilotSaveManager.current.GetVehicleSave(PilotSaveManager.currentVehicle.vehicleName)
                    .GetCampaignSave(vtc.campaignID);
                Loadout loadout = new Loadout();
                loadout.normalizedFuel = campaignSave.currentFuel;
                loadout.cmLoadout = [999, 999];
                if (campaignSave.currentWeapons != null)
                {
                    loadout.hpLoadout = campaignSave.currentWeapons;
                }
                else
                    loadout.hpLoadout = new string[PilotSaveManager.currentVehicle.hardpointCount];
                
                VehicleEquipper.loadout = loadout;
                if (PilotSaveManager.currentCampaign.isCustomScenarios)
                {
                    VTScenario.LaunchScenario(PilotSaveManager.currentScenario.customScenarioInfo);
                }
                else
                {
                    LoadingSceneController.LoadScene(PilotSaveManager.currentScenario.mapSceneName);
                }
            }
            else
            {
                vts.totalBudget = 999999;
                LoadingSceneController.LoadSceneImmediate("VehicleConfiguration");
            }
        }
        else
        {
            Loadout loadout = new Loadout();
            loadout.normalizedFuel = PilotSaveManager.currentScenario.forcedFuel;
            
            if (PilotSaveManager.currentVehicle == null)
                throw new NullReferenceException($"Current Vehicle is null");
            
            loadout.hpLoadout = new string[PilotSaveManager.currentVehicle.hardpointCount];
            loadout.cmLoadout = [99999, 99999];
            
            if (PilotSaveManager.currentScenario.forcedEquips != null)
            {
                foreach (CampaignScenario.ForcedEquip forcedEquip in PilotSaveManager.currentScenario.forcedEquips)
                {
                    loadout.hpLoadout[forcedEquip.hardpointIdx] = forcedEquip.weaponName;
                }
            }
            VehicleEquipper.loadout = loadout;
            if (PilotSaveManager.currentCampaign.isCustomScenarios)
            {
                VTScenario.LaunchScenario(PilotSaveManager.currentScenario.customScenarioInfo);
            }
            else
            {
                LoadingSceneController.LoadScene(PilotSaveManager.currentScenario.mapSceneName);
            }
        }
    }

    private void Update()
    {
        if (Input.GetKey(KeyCode.RightAlt) && Input.GetKeyDown(KeyCode.J))
        {
            _showWindow = !_showWindow;
        }
    }

    private void OnGUI()
    {
        if (_showWindow) 
            _windowRect = GUI.Window(1156, _windowRect, GUIWindow, "Auto Start Mission (RAlt + J)");
    }

    private void GUIWindow(int windowIdx)
    {
        GUI.DragWindow(new Rect(0, 0, 10000, 20));
        GUILayout.BeginVertical();
        {
            GUILayout.BeginHorizontal();
            {
                GUILayout.Label("Load on start: ");
                _settings.autoLoad = GUILayout.Toggle(_settings.autoLoad, "");
            }
            GUILayout.EndHorizontal();

            if (_settings.autoLoad)
            {
                GUILayout.BeginHorizontal();
                {
                    GUILayout.Label("Wait for main menu: ");
                    _settings.waitForMainMenu = GUILayout.Toggle(_settings.waitForMainMenu, "");
                }
                GUILayout.EndHorizontal();
                
                GUILayout.BeginHorizontal();
                {
                    GUILayout.Label("Skip configurator scene: ");
                    _settings.skipConfigurator = GUILayout.Toggle(_settings.skipConfigurator, "");
                }
                GUILayout.EndHorizontal();
            }
            
            // Pilot Select
            GUILayout.BeginHorizontal();
            {
                GUILayout.Label("Pilot: ");
                if (!_pilotDropDown)
                {
                    if (GUILayout.Button(_settings.pilotName))
                        _pilotDropDown = true;
                }
                else
                {
                    // Pilot List
                    GUILayout.BeginVertical();
                    _pilotDropDownPosition = GUILayout.BeginScrollView(_pilotDropDownPosition, false, true);
                    {
                        if (!_pilotsLoaded)
                        {
                            PilotSaveManager.LoadPilotsFromFile();
                            _pilotsLoaded = true;
                        }
                        
                        var pilots = PilotSaveManager.pilots;
                        foreach (var pilotSave in pilots)
                        {
                            if (GUILayout.Button(pilotSave.Key))
                            {
                                _settings.pilotName = pilotSave.Key;
                                _pilotDropDown = false;
                            }
                        }
                    }
                    GUILayout.EndScrollView();
                    GUILayout.EndVertical();
                }
            }
            GUILayout.EndHorizontal();
            // Vehicle Select
            GUILayout.BeginHorizontal();
            {
                GUILayout.Label("Vehicle: ");
                if (!_vehicleDropDown)
                {
                    if (GUILayout.Button(_settings.vehicleName))
                    {
                        _vehicleDropDown = true;
                    }
                }
                else
                {
                    // Vehicle List
                    GUILayout.BeginVertical();
                    _vehicleDropDownPosition = GUILayout.BeginScrollView(_vehicleDropDownPosition, false, true);
                    {
                        var vehicles = VTResources.finalPVList;
                        foreach (var playerVehicle in vehicles)
                        {
                            if (GUILayout.Button(playerVehicle.vehicleName))
                            {
                                _settings.vehicleName = playerVehicle.vehicleName;

                                _settings.campaignId = "";
                                _settings.campaignName = "";

                                _settings.scenarioId = "";
                                _settings.scenarioName = "";
                                
                                _vehicleDropDown = false;
                            }
                        }
                    }
                    GUILayout.EndScrollView();
                    GUILayout.EndVertical();
                }
            }
            GUILayout.EndHorizontal();
            
            
            if (VTResources.finalPVList.Count > 0 && VTResources.finalPVList.Any(pv => pv.vehicleName == _settings.vehicleName))
            {
                // Campaign Select
                GUILayout.BeginHorizontal();
                {
                    GUILayout.Label("Campaign: ");
                    if (!_campaignDropDown)
                    {
                        if (GUILayout.Button(_settings.campaignName))
                        {
                            _campaignDropDown = true;
                        }
                    }
                    else
                    {
                        // Campaign List
                        GUILayout.BeginVertical();
                                
                        if (GUILayout.Button("Reload Custom Campaigns"))
                        {
                            VTResources.LoadAllCustomCampaignsLOD();
                            VTResources.LoadStandaloneLODInfos();
                        }
                        
                        GUILayout.Space(8);
                        
                        _campaignDropDownPosition = GUILayout.BeginScrollView(_campaignDropDownPosition, false, true, GUILayout.Height(200));
                        {
                            var campaigns = GetCampaigns(_settings.vehicleName);
                            foreach (var campaignInfo in campaigns)
                            {
                                if (GUILayout.Button(campaignInfo.campaignName))
                                {
                                    _settings.campaignName = campaignInfo.campaignName;
                                    _settings.campaignId = campaignInfo.campaignID;
                                    
                                    _settings.scenarioName = "";
                                    _settings.scenarioId = "";
                                    
                                    _campaignDropDown = false;
                                }
                            }
                        }
                        GUILayout.EndScrollView();
                        GUILayout.EndVertical();
                    }
                }
                GUILayout.EndHorizontal();
                

                // Scenario Select
                if (_settings.campaignId != "")
                {
                    LODCampaignInfo targetCampaign = GetCampaign(_settings.campaignId, _settings.vehicleName);
                    if (targetCampaign != null)
                    {
                        GUILayout.BeginHorizontal();
                        {
                            GUILayout.Label("Scenario: ");
                            if (!_scenarioDropDown)
                            {
                                if (GUILayout.Button(_settings.scenarioName))
                                {
                                    _scenarioDropDown = true;
                                }
                            }
                            else
                            {
                                // Scenario List
                                GUILayout.BeginVertical();
                                _scenarioDropDownPosition = GUILayout.BeginScrollView(_scenarioDropDownPosition, false, true, GUILayout.Height(200));
                                {
                                    var scenarios = targetCampaign.scenarios;
                                    foreach (var lodScenarioInfo in scenarios)
                                    {
                                        if (GUILayout.Button(lodScenarioInfo.scenarioName))
                                        {
                                            _settings.scenarioName = lodScenarioInfo.scenarioName;
                                            _settings.scenarioId = lodScenarioInfo.scenarioID;
                                            
                                            _scenarioDropDown = false;
                                        }
                                    }
                                }
                                GUILayout.EndScrollView();
                                GUILayout.EndVertical();
                            }
                        }
                        GUILayout.EndHorizontal();
                    }
                }
            }
            
            if (_settings.campaignId != "" && _settings.scenarioId != "")
            {
                if (GUILayout.Button("Load Scenario"))
                {
                    AutoLoadScenario();
                }
                
                if (GUILayout.Button("Load Scenario (Skip Configurator)"))
                {
                    AutoLoadScenario(true);
                }
            }

            if (GUILayout.Button("Save settings"))
            {
                SaveSettings();
            }

        }
        GUILayout.EndVertical();
    }

    private List<LODCampaignInfo> GetCampaigns(string vehicleName)
    {
        List<LODCampaignInfo> campaigns = new List<LODCampaignInfo>();

        if (VTResources.finalPVList.All(pv => pv.vehicleName != vehicleName))
        {
            return campaigns;
        }
        
        
        // Get built in campaigns
        foreach (var builtInCampaign in VTResources.builtInCampaignsLOD.campaigns)
        {
            if (builtInCampaign.vehicle == vehicleName)
                campaigns.Add(builtInCampaign);
        }
        
        var pv = VTResources.finalPVList.FirstOrDefault(pv => pv.vehicleName == vehicleName);
        if (pv != null)
        {
            if (pv.standaloneCustomScenarios == null)
                VTResources.LoadStandaloneLODInfos();
            campaigns.Add(pv.standaloneCustomScenarios);
        }
        
        // Get custom campaigns
        List<LODCampaignInfo> customCampaigns = new List<LODCampaignInfo>();
        VTResources.GetCustomCampaignsLOD(customCampaigns, vehicleName);
        foreach (var customCampaign in customCampaigns)
        {
            campaigns.Add(customCampaign);
        }

        return campaigns;
    }

    private LODCampaignInfo GetCampaign(string campaignId, string vehicleName)
    {
        var builtInCampaign = VTResources.builtInCampaignsLOD?.GetCampaign(campaignId);
        if (builtInCampaign != null)
            return builtInCampaign;
        
        var pv = VTResources.finalPVList.FirstOrDefault(pv => pv.vehicleName == vehicleName);
        if (pv != null && pv.standaloneCustomScenarios?.campaignID == campaignId)
        {
            return pv.standaloneCustomScenarios;
        }
        
        return VTResources.GetCustomCampaignLOD(campaignId);
    }

    private void LoadSettings()
    {
        var fileName = Path.Combine(ModFolder, "settings.json");
        if (File.Exists(fileName))
        {
            var fileContents = File.ReadAllText(fileName);
            _settings = JsonConvert.DeserializeObject<Settings>(fileContents);
        }
        else
        {
            SaveSettings();
        }
    }

    private void SaveSettings()
    {
        var fileName = Path.Combine(ModFolder, "settings.json");
        if (_settings == null)
            _settings = new Settings();
        File.WriteAllText(fileName, JsonConvert.SerializeObject(_settings, Formatting.Indented));
    }
}

[Serializable]
public class Settings
{
    public string vehicleName;
    public string pilotName;
    
    public string campaignName;
    public string campaignId;
    
    public string scenarioName;
    public string scenarioId;
    
    public bool autoLoad;
    public bool waitForMainMenu;
    public bool skipConfigurator;
}