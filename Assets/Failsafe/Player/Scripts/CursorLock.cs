using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using Failsafe.PlayerMovements;

public class CursorLock : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private bool _lockCursor = true;
    
    private EventSystem _eventSystem;
    private GameObject _lastHoveredObject = null;
    private bool _isCursorLocked;
    private PlayerControlBlocker _controlBlocker;

    public bool IsCursorLocked => _isCursorLocked;

    private void Start()
    {
        _controlBlocker = GetComponentInParent<PlayerControlBlocker>();
        // Первичный поиск EventSystem
        _eventSystem = EventSystem.current;
        SetCursorLocked(_lockCursor);
    }

    private void Update()
    {
        if (!_isCursorLocked)
            return;

        // Opening/closing keeps the cursor locked, but must not send clicks
        // through the inventory transition to world-space UI under the crosshair.
        if (_controlBlocker != null &&
            (_controlBlocker.IsLockedBy(PlayerControlLockIds.InventoryOpened) ||
             _controlBlocker.IsLockedBy(PlayerControlLockIds.Implantation)))
        {
            ClearVirtualHover();
            return;
        }

        // 1. Проверяем наличие EventSystem (если вдруг его не было на старте)
        if (_eventSystem == null)
        {
            _eventSystem = EventSystem.current;
            if (_eventSystem == null) return; 
        }

        // 2. Создаем данные виртуального указателя в центре экрана
        PointerEventData pointerData = new PointerEventData(_eventSystem)
        {
            position = new Vector2(Screen.width / 2f, Screen.height / 2f)
        };

        // 3. Выполняем Raycast по элементам интерфейса
        List<RaycastResult> results = new List<RaycastResult>();
        _eventSystem.RaycastAll(pointerData, results);

        // 4. Определяем объект под "прицелом" (самый верхний — индекс 0)
        GameObject currentHovered = (results.Count > 0) ? results[0].gameObject : null;

        // 5. Обрабатываем наведение (Hover) и нажатия (Click)
        HandleHover(currentHovered, pointerData);
        HandleClick(currentHovered, pointerData);
    }

    public void SetCursorLocked(bool locked)
    {
        _isCursorLocked = locked;
        Cursor.lockState =
            locked
                ? CursorLockMode.Locked
                : CursorLockMode.None;
        Cursor.visible = !locked;

        if (!locked)
            ClearVirtualHover();
    }

    private void ClearVirtualHover()
    {
        if (_lastHoveredObject == null)
            return;

        if (_eventSystem != null)
        {
            PointerEventData pointerData =
                new PointerEventData(_eventSystem)
                {
                    position = new Vector2(
                        Screen.width / 2f,
                        Screen.height / 2f)
                };

            ExecuteEvents.Execute(
                _lastHoveredObject,
                pointerData,
                ExecuteEvents.pointerExitHandler);
        }

        _lastHoveredObject = null;
    }

    private void HandleHover(GameObject current, PointerEventData data)
    {
        // Если объект под прицелом изменился
        if (current != _lastHoveredObject)
        {
            // Уводим "курсор" со старого объекта
            if (_lastHoveredObject != null)
            {
                ExecuteEvents.Execute(_lastHoveredObject, data, ExecuteEvents.pointerExitHandler);
            }

            // Наводим "курсор" на новый объект
            if (current != null)
            {
                ExecuteEvents.Execute(current, data, ExecuteEvents.pointerEnterHandler);
            }

            _lastHoveredObject = current;
        }
    }

    private void HandleClick(GameObject current, PointerEventData data)
    {
        if (current == null) return;

        // Нажали левую кнопку мыши
        if (Input.GetMouseButtonDown(0))
        {
            ExecuteEvents.Execute(current, data, ExecuteEvents.pointerDownHandler);
        }
        
        // Отпустили левую кнопку мыши
        if (Input.GetMouseButtonUp(0))
        {
            ExecuteEvents.Execute(current, data, ExecuteEvents.pointerUpHandler);
            // Выполняем само действие клика
            ExecuteEvents.Execute(current, data, ExecuteEvents.pointerClickHandler);
        }
    }
}
