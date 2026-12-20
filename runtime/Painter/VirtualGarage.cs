using System;
using System.IO;
using UnityEngine;
using Apocars;
using Slot = Apocars.GarageBook.Slot;

namespace CarRecolorizator
{
    internal partial class Recolorizator
    {
        private bool inGarage, creativeBank;
        private GarageBook bank;
        private int garageGeneration, slotIndex;
        private string slotName, garageMessage, confirmOperation, queuedOperation;
        private Texture2D thumbnail;
        private Vector2 garageScroll;
        private const int ImageW = 160, ImageH = 90;

        private void LeaveGarage()
        {
            inGarage = false;
            bank = null;
            confirmOperation = queuedOperation = null;
            if (thumbnail != null) Destroy(thumbnail);
            thumbnail = null;
        }

        private void EnterGarage(bool creative)
        {
            if (pending.Count != 0) { status = "Apply or cancel your changes first."; return; }
            LeaveGarage();
            inGarage = true;
            garageGeneration = GarageSave.Generation;
            creativeBank = creative && Plugin.CreativeOn.Value;
            garageScroll = Vector2.zero;
            if (!viewLocked && Plugin.FreezeView.Value) LockView();
            try
            {
                if (!creativeBank && !GarageSave.Ready) throw new InvalidOperationException("Load a game to use survival storage.");
                bank = creativeBank ? GarageBook.Creative(Path.Combine(BepInEx.Paths.ConfigPath, "SUKA", "Presets"))
                                    : GarageBook.Decode(GarageSave.Data);
                PickSlot(0);
            }
            catch (Exception ex) { bank = null; garageMessage = ex.Message; }
        }

        private void PickSlot(int index)
        {
            slotIndex = index;
            confirmOperation = queuedOperation = null;
            var slot = bank.slots[index];
            slotName = slot?.label ?? (car != null ? Model(car) : "");
            garageMessage = bank.errors[index] ?? "";
            if (thumbnail != null) Destroy(thumbnail);
            thumbnail = null;
            if (slot?.photo == null || slot.photo.Length != ImageW * ImageH * 4) return;
            try
            {
                var bytes = Convert.FromBase64String(slot.photo);
                if (bytes.Length != ImageW * ImageH * 3) return;
                thumbnail = new Texture2D(ImageW,ImageH,TextureFormat.RGB24,false);
                thumbnail.LoadRawTextureData(bytes);
                thumbnail.Apply(false,true);
            }
            catch { if (thumbnail != null) Destroy(thumbnail); thumbnail = null; }
        }

        // Render once when storing. No live cameras or vehicle copies remain in storage.
        private string TakePhoto()
        {
            RenderTexture rt = null;
            GameObject rig = null;
            Texture2D image = null;
            var prev = RenderTexture.active;
            try
            {
                var b = BoundsOf(car);
                rig = new GameObject("SUKA garage preview") { hideFlags=HideFlags.HideAndDontSave };
                var camera = rig.AddComponent<Camera>();
                camera.enabled=false;
                camera.fieldOfView=35;
                camera.aspect=ImageW/(float)ImageH;
                var dir = (car.transform.right * .85f + car.transform.forward * .55f + Vector3.up * .32f).normalized;
                float distance = Mathf.Max(3f,b.extents.magnitude * 2.45f);
                rig.transform.position=b.center+dir*distance;
                rig.transform.LookAt(b.center);
                camera.farClipPlane=distance*2.5f;
                rt=RenderTexture.GetTemporary(ImageW,ImageH,16);
                camera.targetTexture=rt;
                camera.Render();
                camera.targetTexture=null;
                RenderTexture.active=rt;
                image=new Texture2D(ImageW,ImageH,TextureFormat.RGB24,false);
                image.ReadPixels(new Rect(0,0,ImageW,ImageH),0,0,false);
                return Convert.ToBase64String(image.GetRawTextureData());
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Garage preview omitted: "+ex.Message); return ""; }
            finally
            {
                RenderTexture.active=prev;
                if (rig!=null) Destroy(rig);
                if (image!=null) Destroy(image);
                if (rt!=null) RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static void Placement(string data, out Vector3 position, out Quaternion rotation)
        {
            var player=GameObject.FindWithTag("Player");
            if (player==null) throw new InvalidOperationException("No player found.");
            var from=player.transform;
            var forward=Vector3.ProjectOnPlane(Camera.main!=null ? Camera.main.transform.forward : from.forward,Vector3.up).normalized;
            if (forward.sqrMagnitude<0.5f) forward=Vector3.forward;
            var dimensions=GarageCars.Dimensions(data);
            var size=dimensions.size;
            var center=dimensions.center;
            if (!(size.x>0 && size.y>0 && size.z>0 && size.magnitude<80 && center.magnitude<80))
                throw new InvalidDataException("Invalid vehicle dimensions.");
            rotation=Quaternion.LookRotation(Vector3.Cross(forward,Vector3.up),Vector3.up);
            var half=size*.5f;
            var aim=from.position+forward*Mathf.Max(6,half.x+3);
            // Reject occupied ground, including another car or a movable item.
            if (!Physics.Raycast(aim+Vector3.up*3f,Vector3.down,out var hit,8f,~0,QueryTriggerInteraction.Ignore)
                || hit.rigidbody!=null || hit.normal.y<.96f || hit.point.y>from.position.y+1.25f)
                throw new InvalidOperationException("Face open, level ground about six metres ahead.");
            var middle=hit.point+Vector3.up*(half.y+.25f);
            if (Physics.CheckBox(middle,half+new Vector3(.2f,.03f,.2f),rotation,~0,QueryTriggerInteraction.Ignore))
                throw new InvalidOperationException("The space ahead is blocked. Move to a flat, open area.");
            position=middle-rotation*center;
        }

        private void SaveSlot(Slot replacement)
        {
            if (creativeBank) bank.WriteCreative(slotIndex,replacement);
            else { GarageSave.Data=bank.With(slotIndex,replacement); bank.slots[slotIndex]=replacement; }
        }

        private void RunGarageAction()
        {
            string operation=queuedOperation;
            queuedOperation=confirmOperation=null;
            try
            {
                if (bank==null || bank.errors[slotIndex]!=null || !Plugin.GarageOn.Value ||
                    garageGeneration!=GarageSave.Generation || (creativeBank ? !Plugin.CreativeOn.Value : !GarageSave.Ready))
                    throw new InvalidOperationException("Garage unavailable. Reopen after loading.");
                var slot=bank.slots[slotIndex];
                string message;
                if (operation=="Store" && slot==null)
                {
                    if (car==null || Camera.main==null || BoundsOf(car).SqrDistance(Camera.main.transform.position)>36)
                        throw new InvalidOperationException("Stand near the parked car and reopen the garage.");
                    var go=car.gameObject;
                    if (GameObject.FindWithTag("Player")==null) throw new InvalidOperationException("Wait for the game to finish loading.");
                    var record=new Slot {model=Model(car), car=GarageCars.Capture(go), looks=CaptureLooks(go),
                        fuel=GarageValues.Fuel(go), photo=TakePhoto() };
                    record=record.Renamed(string.IsNullOrWhiteSpace(slotName) ? record.model : slotName);
                    Store.ValidateGarageLooks(record.looks);
                    if (creativeBank) SaveSlot(record);
                    else
                    {
                        // Verify the exact encoded record before removing a single object.
                        string next=bank.With(slotIndex,record);
                        var check=GarageBook.Decode(next).slots[slotIndex];
                        if (check.car!=record.car || check.looks!=record.looks || string.IsNullOrEmpty(GarageCars.Model(check.car)))
                            throw new InvalidDataException("Snapshot verification failed.");
                        GarageCars.Remove(go);
                        GarageSave.Data=next;
                        bank.slots[slotIndex]=record;
                        car=null;
                        try { ForgetLooks(go); } catch (Exception e) { Err("Stored appearance cleanup",e); }
                    }
                    message=creativeBank ? "Preset saved. The original is still here." : "Stored. Save the game to keep this change.";
                }
                else if (operation=="Summon" && slot!=null)
                {
                    Store.ValidateGarageLooks(slot.looks);
                    Placement(slot.car,out var pos,out var rot);
                    string after=creativeBank ? null : bank.With(slotIndex,null);
                    var go=GarageCars.Spawn(slot.car,pos,rot);
                    try { RestoreLooks(go,slot.looks); }
                    catch
                    {
                        try { ForgetLooks(go); } finally { GarageCars.Rollback(go); }
                        throw;
                    }
                    if (!creativeBank) { GarageSave.Data=after; bank.slots[slotIndex]=null; }
                    message=creativeBank ? "Spawned a copy." : "Retrieved. Save the game to keep this change.";
                }
                else if (operation=="Rename" && slot!=null) { SaveSlot(slot.Renamed(slotName)); message="Renamed."; }
                else if (operation=="Delete" && slot!=null) { SaveSlot(null); message="Slot cleared."; }
                else return;
                PickSlot(slotIndex);
                garageMessage=message;
            }
            catch (Exception e) { garageMessage=e.Message; Plugin.Log.LogWarning("Garage "+operation+": "+e); }
        }

        private void DrawGarage()
        {
            bool switchBank=false, close=false;
            int pick=-1;
            string request=null;
            GUILayout.BeginHorizontal();
            GUILayout.Label(creativeBank ? "CREATIVE   /   Reusable presets" : "SURVIVAL   /   This save");
            if (Plugin.CreativeOn.Value && GUILayout.Button(creativeBank ? "Survival" : "Creative")) switchBank=true;
            if (GUILayout.Button("Close")) close=true;
            GUILayout.EndHorizontal();
            if (bank!=null)
            {
                garageScroll=GUILayout.BeginScrollView(garageScroll,GUILayout.ExpandHeight(true));
                var slot=bank.slots[slotIndex];
                GUILayout.Label("Slot "+(slotIndex+1).ToString("00")+"    "+(slot!=null ?
                    slot.model + (string.IsNullOrEmpty(slot.fuel) ? "" : "    Fuel "+slot.fuel) :
                    car==null ? "Stand near a parked vehicle to store it." : "Nearby: "+car.name));
                if (bank.errors[slotIndex]==null)
                {
                    GUILayout.BeginHorizontal();
                    if (thumbnail!=null) GUILayout.Label(thumbnail,GUILayout.Width(ImageW+8),GUILayout.Height(ImageH+8));
                    GUILayout.BeginVertical();
                    slotName=GUILayout.TextField(slotName,48);
                    if (confirmOperation!=null)
                    {
                        GUILayout.Label(confirmOperation=="Delete" ? "Permanently delete this slot?" :
                            "Remove this car from the world? Unload all cargo first.");
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("Confirm "+confirmOperation)) queuedOperation=confirmOperation;
                        if (GUILayout.Button("Cancel")) confirmOperation=null;
                        GUILayout.EndHorizontal();
                    }
                    else if (slot==null)
                    {
                        GUI.enabled=car!=null;
                        if (GUILayout.Button(creativeBank ? "Save a preset" : "Store vehicle")) request="Store";
                        GUI.enabled=true;
                    }
                    else
                    {
                        if (GUILayout.Button(creativeBank ? "Spawn a copy" : "Summon and empty slot")) request="Summon";
                        GUILayout.BeginHorizontal();
                        if (GUILayout.Button("Rename")) request="Rename";
                        if (GUILayout.Button("Delete")) request="Delete";
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                }
                GUILayout.Label(creativeBank ? "Share files in BepInEx/config/SUKA/Presets. Reopen to reload." :
                    "Unload cargo before storing. Save the game after every transfer.");
                for (int row=0; row<10; row++)
                {
                    GUILayout.BeginHorizontal();
                    for (int col=0; col<2; col++)
                    {
                        int i=row*2+col;
                        string name=bank.errors[i]!=null ? "File error" : bank.slots[i]?.label ?? "Empty";
                        if (name.Length>19) name=name.Substring(0,18)+"…";
                        var color=GUI.backgroundColor;
                        if (i==slotIndex) GUI.backgroundColor=new Color(.40f,.93f,.77f);
                        if (GUILayout.Button((i==slotIndex ? "> " : "")+(i+1).ToString("00")+"   "+name,
                            GUILayout.Width(Mathf.Max(132,(sizeW-70)*.5f)))) pick=i;
                        GUI.backgroundColor=color;
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }
            GUILayout.Label(garageMessage ?? "");
            if (close) Close();
            else if (switchBank) EnterGarage(!creativeBank);
            else if (pick>=0) PickSlot(pick);
            else if (request!=null)
            {
                if (request=="Delete" || (request=="Store" && !creativeBank)) confirmOperation=request;
                else queuedOperation=request;
            }
        }
    }
}
