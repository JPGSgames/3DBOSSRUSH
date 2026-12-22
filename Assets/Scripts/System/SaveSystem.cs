using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public class BossSave
{
    public string name;
    public int damageTaken;
}

[Serializable]
public class SaveData
{
    public int version = 1;
    public string savedAt;
    public Vector3 playerPosition;
    public Quaternion playerRotation;
    public int playerDamage; // 받은 피해 (이 값이 없던 저장은 0 = 가득 찬 체력)
    public int difficulty = -1; // 저장할 때의 난이도 (이 값이 없던 저장은 -1 = 지금 난이도 그대로)
    public float cameraYaw, cameraPitch, cameraDistance;
    public List<BossSave> bosses = new List<BossSave>();
}

/// <summary>
/// 저장 슬롯을 JSON 파일로 읽고 씁니다.
/// 0번 = 자동 저장 전용, 1 ~ ManualSlotCount = 직접 저장 슬롯
/// </summary>
public static class SaveSystem
{
    public const int AutoSlot = 0;
    public const int ManualSlotCount = 5;

    static string PathOf(int slot) => Path.Combine(Application.persistentDataPath,
        slot == AutoSlot ? "save_auto.json" : $"save_{slot}.json");

    public static string NameOf(int slot) => slot == AutoSlot ? "자동 저장" : $"슬롯 {slot}";

    public static bool Has(int slot) => File.Exists(PathOf(slot));

    public static bool HasAny
    {
        get
        {
            for (int i = AutoSlot; i <= ManualSlotCount; i++)
                if (Has(i)) return true;
            return false;
        }
    }

    /// <summary>예전 게임 이름(3dbossrush)의 저장 폴더를 이어받고, 슬롯이 없던 이전 버전의 save.json을 슬롯 1로 옮깁니다.</summary>
    public static void MigrateOldSave()
    {
        CopyFromOldName();
        try
        {
            string old = Path.Combine(Application.persistentDataPath, "save.json");
            if (File.Exists(old) && !Has(1)) File.Move(old, PathOf(1));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"이전 저장 파일을 옮기지 못했습니다: {e.Message}");
        }
    }

    /// <summary>저장 폴더는 게임 이름을 따라가므로, 새 폴더에 저장이 없으면 예전 이름 폴더의 저장을 복사합니다(원본은 그대로 둠).</summary>
    static void CopyFromOldName()
    {
        try
        {
            if (HasAny) return;
            string oldDir = Path.Combine(Path.GetDirectoryName(Application.persistentDataPath), "3dbossrush");
            if (!Directory.Exists(oldDir)) return;
            foreach (string file in Directory.GetFiles(oldDir, "save*.json"))
                File.Copy(file, Path.Combine(Application.persistentDataPath, Path.GetFileName(file)), false);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"예전 이름의 저장 파일을 가져오지 못했습니다: {e.Message}");
        }
    }

    public static bool Write(int slot, SaveData data)
    {
        try
        {
            data.savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            // 쓰는 도중 꺼져도 기존 저장이 깨지지 않도록 임시 파일에 쓴 뒤 교체
            string path = PathOf(slot);
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data, true));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"저장 실패: {e.Message}");
            return false;
        }
    }

    public static SaveData Read(int slot)
    {
        if (!Has(slot)) return null;
        try
        {
            return JsonUtility.FromJson<SaveData>(File.ReadAllText(PathOf(slot)));
        }
        catch (Exception e)
        {
            Debug.LogError($"불러오기 실패: {e.Message}");
            return null;
        }
    }
}
