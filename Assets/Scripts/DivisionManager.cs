using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

public class DivisionManager : MonoBehaviour
{
    [SerializeField] private CardSprites cardSprites;
    // Masses/Cards/의 Sprite들에 붙인 Addressables label
    [SerializeField] private AssetLabelReference cardLabel;

    private AsyncOperationHandle<IList<Sprite>> loadHandle;
    private AsyncOperationHandle<IList<IResourceLocation>> locationHandle;
    private readonly List<Sprite> createdSprites = new List<Sprite>();

    public bool IsDivided { get; private set; }
    public event Action OnDivided;

    // 곡을 고른 뒤 GameManager가 부른다. usedScenes는 프롬프트에 나온 장면들로, 이미지가 없으면 경고한다
    public void Divide(string cardFolder, ICollection<int> usedScenes)
    {
        if (IsDivided || loadHandle.IsValid()) return;
        StartCoroutine(LoadAndDivide(cardFolder, usedScenes));
    }

    private IEnumerator LoadAndDivide(string cardFolder, ICollection<int> usedScenes)
    {
        // 모든 곡의 카드에 같은 label이 붙어 있고 곡마다 같은 이름(주님말씀)도 있으므로
        // 주소(Assets/Masses/Cards/곡/장면.png)로 고른 곡의 폴더에 있는 카드만 고른다
        locationHandle = Addressables.LoadResourceLocationsAsync(cardLabel, typeof(Sprite));
        yield return locationHandle;

        if (locationHandle.Status != AsyncOperationStatus.Succeeded)
        {
            Debug.LogError($"[DivisionManager] Failed to find sprites with label '{cardLabel.labelString}': {locationHandle.OperationException}");
            Addressables.Release(locationHandle);
            yield break;
        }

        string folder = $"/{cardFolder}/";
        List<IResourceLocation> locations = new List<IResourceLocation>();
        foreach (IResourceLocation location in locationHandle.Result)
        {
            if (location.PrimaryKey.Contains(folder) || location.InternalId.Contains(folder))
                locations.Add(location);
        }

        if (locations.Count == 0)
        {
            Debug.LogError($"[DivisionManager] No sprite with label '{cardLabel.labelString}' in Masses/Cards/{cardFolder}/.");
            Addressables.Release(locationHandle);
            yield break;
        }

        loadHandle = Addressables.LoadAssetsAsync<Sprite>(locations, null);
        yield return loadHandle;
        Addressables.Release(locationHandle);

        if (loadHandle.Status != AsyncOperationStatus.Succeeded)
        {
            Debug.LogError($"[DivisionManager] Failed to load sprites in Masses/Cards/{cardFolder}/: {loadHandle.OperationException}");
            yield break;
        }

        // 파일 이름 = CardName 이름. 그 CardName 값이 장면 번호가 된다
        cardSprites.Clear();
        foreach (Sprite source in loadHandle.Result)
        {
            // macOS에서 만든 한글 파일 이름은 자모가 분리된(NFD) 형태일 수 있다
            string name = source.name.Normalize(NormalizationForm.FormC);
            if (!Enum.TryParse(name, out CardName cardName) || !Enum.IsDefined(typeof(CardName), cardName))
            {
                Debug.LogWarning($"[DivisionManager] Sprite '{source.name}' does not match any CardName. Skipped.");
                continue;
            }
            cardSprites.SetScene(cardName, Divide(source));
        }

        foreach (int scene in usedScenes)
        {
            if (!cardSprites.HasScene(scene))
                Debug.LogWarning($"[DivisionManager] No image for CardName.{(CardName)scene} in Masses/Cards/{cardFolder}/.");
        }

        IsDivided = true;
        OnDivided?.Invoke();
    }

    // source를 세로 Rows * 가로 Columns 조각으로 나눈다. row 0이 맨 위
    private Sprite[] Divide(Sprite source)
    {
        Rect rect = source.textureRect;

        Sprite[] cards = new Sprite[CardSprites.Rows * CardSprites.Columns];
        for (int row = 0; row < CardSprites.Rows; row++)
        {
            for (int column = 0; column < CardSprites.Columns; column++)
            {
                // 1024 / 3처럼 나누어떨어지지 않으면 조각 경계가 소수가 되고, Sprite.Create가 0 크기 Sprite를 만든다
                // 경계를 정수 픽셀로 반올림해 조각들이 틈 없이 원본을 덮게 한다
                // 텍스처 좌표는 아래에서 위로 증가하므로 row를 위에서부터 센다
                float left = rect.x + Mathf.Round(rect.width * column / CardSprites.Columns);
                float right = rect.x + Mathf.Round(rect.width * (column + 1) / CardSprites.Columns);
                float top = rect.yMax - Mathf.Round(rect.height * row / CardSprites.Rows);
                float bottom = rect.yMax - Mathf.Round(rect.height * (row + 1) / CardSprites.Rows);
                Rect pieceRect = Rect.MinMaxRect(left, bottom, right, top);

                // 카드 메쉬에는 textureRect만 쓰므로 Tight 메쉬를 만들 필요가 없다
                Sprite card = Sprite.Create(source.texture, pieceRect, new Vector2(0.5f, 0.5f), source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                card.name = $"{source.name}_{row}_{column}";

                cards[row * CardSprites.Columns + column] = card;
                createdSprites.Add(card);
            }
        }
        return cards;
    }

    // 나눈 조각과 불러온 이미지를 모두 내려놓는다. 곡 선택으로 돌아갈 때 부르면 다른 곡으로 다시 Divide할 수 있다
    public void Release()
    {
        // 불러오는 중이었으면 그만둔다
        StopAllCoroutines();
        IsDivided = false;

        foreach (Sprite sprite in createdSprites)
            Destroy(sprite);
        createdSprites.Clear();

        if (cardSprites != null)
            cardSprites.Clear();

        if (locationHandle.IsValid())
            Addressables.Release(locationHandle);
        locationHandle = default;
        if (loadHandle.IsValid())
            loadHandle.Release();
        loadHandle = default;
    }

    private void OnDestroy() => Release();
}
