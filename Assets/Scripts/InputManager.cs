using System;
using UnityEngine;
using UnityEngine.InputSystem;

// 마우스·터치 입력을 읽는다. 곡 버튼을 누르면 그 곡을, 가사를 누르면 그 가사의 박을 알린다
public class InputManager : MonoBehaviour
{
    [SerializeField] private UIManager uiManager;

    // 누른 곡 버튼의 순서. GameManager가 받아 그 곡을 시작한다
    public event Action<int> OnSongSelected;
    // 누른 가사의 박. GameManager가 받아 시점을 옮긴다
    public event Action<int> OnLyricSelected;
    // 곡 선택으로 돌아가기 버튼을 누르거나 Esc를 눌렀다
    public event Action OnBackSelected;

    // 카메라를 좌우로 돌리는 입력. 왼쪽(←, A) -1, 오른쪽(→, D) +1. StageLook이 읽는다
    public float OrbitInput { get; private set; }

    private void Update()
    {
        if (TryGetPress(out Vector2 position))
        {
            if (uiManager.IsOverBack(position))
                OnBackSelected?.Invoke();
            else if (uiManager.TryGetSong(position, out int song))
                OnSongSelected?.Invoke(song);
            else if (uiManager.TryGetLyricBeat(position, out int beat))
                OnLyricSelected?.Invoke(beat);
        }

        Keyboard keyboard = Keyboard.current;
        OrbitInput = 0f;
        if (keyboard != null)
        {
            if (keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed) OrbitInput -= 1f;
            if (keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed) OrbitInput += 1f;
            if (keyboard.escapeKey.wasPressedThisFrame)
                OnBackSelected?.Invoke();
        }

        // 가사 위에서 휠을 굴리면 가사 목록을 넘긴다
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            // 마우스가 올라간 곡 버튼, 가사를 밝힌다
            uiManager.SetPointer(mouse.position.ReadValue());

            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0f && uiManager.IsOverLyrics(mouse.position.ReadValue()))
                uiManager.Scroll(-Mathf.Sign(wheel));
        }
    }

    // 이번 프레임에 눌린 위치(스크린 좌표)
    private static bool TryGetPress(out Vector2 position)
    {
        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            position = mouse.position.ReadValue();
            return true;
        }

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null && touchscreen.primaryTouch.press.wasPressedThisFrame)
        {
            position = touchscreen.primaryTouch.position.ReadValue();
            return true;
        }

        position = default;
        return false;
    }
}
