using System;
using System.Collections.Generic;
using HotLaps.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace HotLaps.UI
{
    /// <summary>La pantalla que está a la vista: de dónde salen los botones y qué hacen B, LB/RB e Y.</summary>
    public struct NavScreen
    {
        public string Key;              // identifica la pantalla: con él se recuerda el último foco
        public VisualElement Scope;
        public Action Back;
        public Action<int> Tab;         // LB (−1) / RB (+1)
        public Action Alt;              // Y
        public string AltHint;
        public string BackHint;         // texto de B en la barra ("Volver" si no se dice otro)
        public string StartHint;        // texto de Start (lo maneja la pantalla, no el navegador)
    }

    /// <summary>Un elemento que se ajusta con izquierda/derecha (deslizador, opción, interruptor).</summary>
    public sealed class NavValue
    {
        public Action<int, float> Step;   // sentido (±1) y aceleración (1 = un toque)
        public Action Reset;              // X: valor de fábrica
        public Action Done;               // se soltó la dirección: momento de registrar el cambio
    }

    /// <summary>
    /// Navegación de todas las pantallas (bloque D), igual con mouse y mando. Siempre hay un elemento con foco (marco y
    /// leve escala animada) y cada pantalla recuerda el último. La cruz o la palanca izquierda mueven el foco por la
    /// posición en pantalla (o ajustan el valor), A elige, B vuelve, LB/RB cambian de pestaña, X vuelve a fábrica.
    /// Abajo va la barra con los botones disponibles, dibujados según el mando.
    /// </summary>
    public sealed class GamepadNavigator
    {
        public const string ItemClass = "nav-item";        // ajustable: no se miran sus hijos
        public const string DefaultClass = "nav-default";  // recibe el foco al abrir la pantalla
        public const string ZoneClass = "nav-zone";        // arriba/abajo no sale de la zona

        public const float StickThreshold = 0.5f;   // zona muerta de la palanca (fracción del recorrido)
        public const float FirstRepeat = 0.35f;     // s hasta que empieza a repetir con la dirección apretada
        public const float Repeat = 0.08f;          // s entre repeticiones
        private const float Appear = 0.2f;          // s de la transición al abrir una pantalla
        public const float ScrollMargin = 24f;      // px que quedan libres al llevar un elemento a la vista
        public const float ScrollTime = 0.15f;      // s de la animación del desplazamiento

        // Último elemento elegido de cada pantalla; dura mientras el juego esté abierto
        private static readonly Dictionary<string, string> Memory = new Dictionary<string, string>();

        private readonly VisualElement root;
        private readonly VisualElement frame;
        private readonly HintBar hints;
        private NavScreen screen;
        private VisualElement current;
        private Vector2 heldDirection;
        private float heldSince, nextRepeat;
        private NavValue pendingDone;
        private bool appear;
        private ScrollView scrolling;               // lista que se está desplazando
        private float scrollFrom, scrollTo, scrollStart;
        private static bool sending;                // el Submit propio no se bloquea

        public VisualElement Current => current;

        /// <summary>Los elementos a los que puede ir el foco en la pantalla actual.</summary>
        public IReadOnlyList<VisualElement> Focusables => Items();

        public static void Forget() => Memory.Clear();

        /// <summary>Deja un elemento como ajustable con izquierda/derecha.</summary>
        public static void SetValue(VisualElement e, NavValue value)
        {
            e.userData = value;
            e.AddToClassList(ItemClass);
        }

        public GamepadNavigator(VisualElement root)
        {
            this.root = root;
            frame = new VisualElement { pickingMode = PickingMode.Ignore, name = "nav-focus" };
            frame.style.position = Position.Absolute;
            HudStyle.Border(frame, 3f, Color.white);
            HudStyle.Radius(frame, 8f);
            frame.style.display = DisplayStyle.None;
            root.Add(frame);
            hints = new HintBar(root);
            // El mouse mueve el mismo foco que el mando
            root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            root.RegisterCallback<AttachToPanelEvent>(_ => Silence(root.panel.visualTree));
            if (root.panel != null) Silence(root.panel.visualTree);
        }

        /// <summary>
        /// UI Toolkit mueve su propio foco con las flechas y la cruz, sin desplazar las listas: se lo anula para que
        /// haya un solo foco, el de este navegador.
        /// </summary>
        private static void Silence(VisualElement tree)
        {
            tree.RegisterCallback<NavigationMoveEvent>(Swallow, TrickleDown.TrickleDown);
            tree.RegisterCallback<NavigationSubmitEvent>(Swallow, TrickleDown.TrickleDown);
        }

        private static void Swallow(EventBase e)
        {
            if (sending) return;
            e.StopPropagation();
            (e.target as VisualElement)?.focusController?.IgnoreEvent(e);
        }

        private bool Active => screen.Scope != null;

        /// <summary>
        /// Llamar en cada Update con la pantalla visible, o con null si no hay ninguna. Usa tiempo sin escala: anda en
        /// pausa.
        /// </summary>
        public void Tick(NavScreen? next)
        {
            bool opened = Show(next);
            if (!Active) return;
            CarInput.PadBlockedFrame = Time.frameCount;   // mientras hay un menú, los botones no le llegan al auto

            Gamepad pad = Gamepad.current;
            Keyboard kb = Typing() ? null : Keyboard.current;
            if (!opened)
            {
                Vector2 stick = pad != null ? pad.leftStick.ReadValue() + pad.dpad.ReadValue() : Vector2.zero;
                if (kb != null && stick.sqrMagnitude < StickThreshold * StickThreshold)
                    stick = new Vector2((kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.leftArrowKey.isPressed ? 1f : 0f),
                        (kb.upArrowKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed ? 1f : 0f));
                Vector2 dir = Mathf.Abs(stick.x) > Mathf.Abs(stick.y)
                    ? new Vector2(Mathf.Abs(stick.x) > StickThreshold ? Mathf.Sign(stick.x) : 0f, 0f)
                    : new Vector2(0f, Mathf.Abs(stick.y) > StickThreshold ? Mathf.Sign(stick.y) : 0f);
                float now = Time.unscaledTime;
                if (dir != Vector2.zero && dir != heldDirection)
                {
                    heldSince = now;
                    nextRepeat = now + FirstRepeat;
                    Move(dir);
                }
                else if (dir != Vector2.zero && now >= nextRepeat)
                {
                    nextRepeat = now + Repeat;
                    // Manteniendo, el ajuste se acelera hasta 5 veces en 1,5 s
                    Move(dir, 1f + 4f * Mathf.Clamp01((now - heldSince - FirstRepeat) / 1.5f));
                }
                if (dir == Vector2.zero) FinishValue();
                heldDirection = dir;

                if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)) Submit();
                if (pad != null)
                {
                    Scroll(pad.rightStick.ReadValue().y);
                    if (pad.buttonSouth.wasPressedThisFrame) Submit();
                    else if (pad.buttonEast.wasPressedThisFrame) Back();
                    else if (pad.buttonWest.wasPressedThisFrame) ResetValue();
                    else if (pad.buttonNorth.wasPressedThisFrame) Alt();
                    else if (pad.leftShoulder.wasPressedThisFrame) Tab(-1);
                    else if (pad.rightShoulder.wasPressedThisFrame) Tab(1);
                }
            }
            AnimateScroll();
            Refresh();
        }

        /// <summary>Escribiendo en un campo de texto las flechas y Enter son del campo.</summary>
        private bool Typing()
        {
            for (var v = root.focusController?.focusedElement as VisualElement; v != null; v = v.parent)
                if (v is TextField) return true;
            return false;
        }

        /// <summary>Cambia de pantalla si hace falta. Devuelve true el cuadro en que se abre.</summary>
        public bool Show(NavScreen? next)
        {
            if (next == null || next.Value.Scope == null)
            {
                Release();
                return false;
            }
            bool opened = screen.Scope == null || screen.Key != next.Value.Key;
            if (opened || screen.Scope != next.Value.Scope)
            {
                FinishValue();
                SetScale(current, false);
                current = null;
                appear = opened;
            }
            screen = next.Value;
            Resolve();
            if (appear) FadeIn(screen.Scope);
            appear = false;
            return opened;
        }

        private void Release()
        {
            if (Active) FinishValue();
            SetScale(current, false);
            current = null;
            screen = default;
            frame.style.display = DisplayStyle.None;
            hints.Show(null);
        }

        /// <summary>Si el foco quedó sin elemento: el último de esta pantalla o el primero.</summary>
        private void Resolve()
        {
            if (current != null && Usable(current) && screen.Scope.Contains(current)) return;
            List<VisualElement> items = Items();
            if (items.Count == 0) { current = null; return; }
            VisualElement found = null;
            if (Memory.TryGetValue(screen.Key, out string name))
                found = items.Find(e => Id(items, e) == name);
            found ??= items.Find(e => e.ClassListContains(DefaultClass)) ?? items[0];
            Focus(found, false);
        }

        private static string Id(List<VisualElement> items, VisualElement e) =>
            string.IsNullOrEmpty(e.name) ? "#" + items.IndexOf(e) : e.name;

        private void Focus(VisualElement e, bool sound)
        {
            if (e == current) return;
            FinishValue();
            SetScale(current, false);
            current = e;
            if (e == null) return;
            SetScale(e, true);
            Memory[screen.Key] = Id(Items(), e);
            ScrollTo(e);
            if (sound) UiSound.Move();
        }

        private static void SetScale(VisualElement e, bool focused)
        {
            if (e == null) return;
            // Los elementos anchos crecen menos (a lo sumo 10 px)
            float width = e.resolvedStyle.width;
            float scale = focused ? 1f + Mathf.Min(0.03f, width > 1f ? 10f / width : 0.02f) : 1f;
            e.style.transitionProperty = new List<StylePropertyName> { "scale" };
            e.style.transitionDuration = new List<TimeValue> { new TimeValue(0.12f) };
            e.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        private static void FadeIn(VisualElement e)
        {
            e.style.transitionDuration = new List<TimeValue> { new TimeValue(0f) };
            e.style.opacity = 0f;
            e.style.translate = new Translate(0f, 14f);
            e.schedule.Execute(() =>
            {
                e.style.transitionProperty = new List<StylePropertyName> { "opacity", "translate" };
                e.style.transitionDuration = new List<TimeValue> { new TimeValue(Appear), new TimeValue(Appear) };
                e.style.opacity = 1f;
                e.style.translate = new Translate(0f, 0f);
            }).StartingIn(20);
        }

        private void Refresh()
        {
            Resolve();
            frame.BringToFront();
            bool show = current != null && current.worldBound.width >= 1f;
            frame.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show)
            {
                Rect r = root.WorldToLocal(current.worldBound);
                frame.style.left = r.xMin - 4f;
                frame.style.top = r.yMin - 4f;
                frame.style.width = r.width + 8f;
                frame.style.height = r.height + 8f;
            }
            hints.Show(Hints());
        }

        private List<(PadButton, string)> Hints()
        {
            var list = new List<(PadButton, string)>();
            var value = current?.userData as NavValue;
            if (value != null || current is Slider) list.Add((PadButton.Horizontal, "Ajustar"));
            list.Add((PadButton.South, "Elegir"));
            if (screen.Back != null) list.Add((PadButton.East, screen.BackHint ?? "Volver"));
            if (value?.Reset != null) list.Add((PadButton.West, "Fábrica"));
            if (screen.Alt != null) list.Add((PadButton.North, screen.AltHint));
            if (screen.Tab != null) list.Add((PadButton.Shoulders, "Pestañas"));
            if (screen.StartHint != null) list.Add((PadButton.Start, screen.StartHint));
            return list;
        }

        // ---------- Acciones (públicas para los tests) ----------

        /// <summary>Mueve el foco en una dirección (x derecha, y arriba) o ajusta el valor elegido.</summary>
        public void Move(Vector2 dir, float acceleration = 1f)
        {
            if (!Active) return;
            Resolve();
            if (current == null) return;
            if (dir.x != 0f && current.userData is NavValue value && value.Step != null)
            {
                value.Step((int)Mathf.Sign(dir.x), acceleration);
                pendingDone = value;
                if (acceleration <= 1f) UiSound.Move();
                return;
            }
            List<VisualElement> items = Items();
            VisualElement next = Nearest(items, current, dir);
            if (next == null && dir.y != 0f) next = Opposite(items, current, dir);
            if (next != null) Focus(next, true);
        }

        public void Submit()
        {
            if (!Active) return;
            Resolve();
            if (current == null) return;
            UiSound.Select();
            if (current is Button b)
            {
                using NavigationSubmitEvent e = NavigationSubmitEvent.GetPooled();
                e.target = b;
                sending = true;
                try { b.SendEvent(e); }
                finally { sending = false; }
            }
            else if (current is DropdownField d && current.userData == null && d.choices.Count > 0)
                d.index = (d.index + 1) % d.choices.Count;
            else if (current.userData is NavValue value)
            {
                value.Step?.Invoke(0, 1f);   // 0: pasar al siguiente
                value.Done?.Invoke();
            }
        }

        public void Back()
        {
            if (!Active || screen.Back == null) return;
            UiSound.Select();
            screen.Back();
        }

        public void ResetValue()
        {
            if (current?.userData is NavValue value && value.Reset != null)
            {
                value.Reset();
                value.Done?.Invoke();
                UiSound.Select();
            }
        }

        public void Alt()
        {
            if (!Active || screen.Alt == null) return;
            UiSound.Select();
            screen.Alt();
        }

        public void Tab(int direction)
        {
            if (!Active || screen.Tab == null) return;
            UiSound.Select();
            screen.Tab(direction);
        }

        /// <summary>Lleva el foco a un elemento de la pantalla actual.</summary>
        public void FocusOn(VisualElement e)
        {
            if (Active && e != null) Focus(e, true);
        }

        private void FinishValue()
        {
            pendingDone?.Done?.Invoke();
            pendingDone = null;
        }

        // ---------- Elementos y geometría ----------

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (!Active || e.deltaPosition.sqrMagnitude < 1f) return;
            // El elemento navegable más externo que contiene al puntero (un interruptor gana sobre sus botones)
            VisualElement hit = null;
            for (var v = e.target as VisualElement; v != null && v != root; v = v.parent)
                if (IsItem(v)) hit = v;
            if (hit != null && screen.Scope.Contains(hit)) Focus(hit, true);
        }

        private static bool IsItem(VisualElement e) =>
            e is Button || e is Slider || e is DropdownField || e.ClassListContains(ItemClass);

        private List<VisualElement> Items()
        {
            var list = new List<VisualElement>();
            if (screen.Scope != null) Collect(screen.Scope, list);
            return list;
        }

        private void Collect(VisualElement e, List<VisualElement> list)
        {
            if (e is Scroller) return;
            if (IsItem(e))
            {
                if (Usable(e)) list.Add(e);
                return;
            }
            foreach (VisualElement child in e.hierarchy.Children()) Collect(child, list);
        }

        private bool Usable(VisualElement e)
        {
            if (e.panel == null || !e.enabledInHierarchy || e.worldBound.width < 1f) return false;
            for (VisualElement p = e; p != null && p != root.parent; p = p.parent)
                if (p.resolvedStyle.display == DisplayStyle.None || p.resolvedStyle.visibility == Visibility.Hidden) return false;
            return true;
        }

        private static VisualElement Zone(VisualElement e)
        {
            while (e != null && !e.ClassListContains(ZoneClass)) e = e.parent;
            return e;
        }

        /// <summary>
        /// El siguiente en esa dirección, por posición en pantalla. Primero los que se solapan de costado (la misma
        /// columna o fila), el de borde más cercano; si no hay ninguno, al subir o bajar se toma el de menor costo
        /// = avance + 2 × separación lateral. De costado solo se salta a algo de la misma fila.
        /// </summary>
        private VisualElement Nearest(List<VisualElement> items, VisualElement from, Vector2 dir)
        {
            Rect a = NavRect(from);
            bool vertical = dir.y != 0f;
            VisualElement zone = vertical ? Zone(from) : null;
            VisualElement best = null, loose = null;
            float bestCost = float.MaxValue, looseCost = float.MaxValue;
            foreach (VisualElement item in items)
            {
                if (item == from || (zone != null && Zone(item) != zone)) continue;
                Rect b = NavRect(item);
                Vector2 delta = b.center - a.center;
                float along = vertical ? -dir.y * delta.y : dir.x * delta.x;   // en la pantalla y crece hacia abajo
                if (along < 4f) continue;
                float gap = vertical
                    ? Mathf.Max(0f, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax))
                    : Mathf.Max(0f, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax));
                float side = Mathf.Abs(vertical ? delta.x : delta.y);
                if (gap <= 0f)
                {
                    float cost = along + 0.2f * side;
                    if (cost < bestCost) { bestCost = cost; best = item; }
                }
                else
                {
                    float cost = along + 2f * gap + 0.2f * side;
                    if (cost < looseCost) { looseCost = cost; loose = item; }
                }
            }
            return best ?? (vertical ? loose : null);
        }

        /// <summary>
        /// Posición del elemento como si las listas estuvieran desplegadas enteras: dentro de una lista se deshace el
        /// desplazamiento y lo que está debajo de ella baja lo que la lista tiene oculto. Así un renglón que no se ve
        /// no se confunde con los botones del pie.
        /// </summary>
        private Rect NavRect(VisualElement e)
        {
            Rect r = e.worldBound;
            if (screen.Scope == null) return r;
            foreach (ScrollView s in screen.Scope.Query<ScrollView>().ToList())
            {
                Rect view = s.contentViewport.worldBound;
                if (s.contentContainer.Contains(e)) r.y += s.scrollOffset.y * view.height / Mathf.Max(1f, s.contentViewport.layout.height);
                else if (r.yMin >= view.yMax - 1f && r.xMin < view.xMax && r.xMax > view.xMin)
                    r.y += Mathf.Max(0f, s.contentContainer.worldBound.height - view.height);
            }
            return r;
        }

        /// <summary>La vuelta: desde un extremo, el más alejado hacia el otro lado de la misma columna y zona.</summary>
        private VisualElement Opposite(List<VisualElement> items, VisualElement from, Vector2 dir)
        {
            Rect a = NavRect(from);
            VisualElement zone = Zone(from), best = null;
            bool bestAligned = false;
            float bestY = 0f;
            foreach (VisualElement item in items)
            {
                if (item == from || (zone != null && Zone(item) != zone)) continue;
                Rect b = NavRect(item);
                bool aligned = b.xMin < a.xMax && b.xMax > a.xMin;
                float y = b.center.y * Mathf.Sign(dir.y);   // bajando (dir.y < 0) gana el de más arriba
                if (best == null || (aligned && !bestAligned) || (aligned == bestAligned && y > bestY))
                {
                    best = item;
                    bestAligned = aligned;
                    bestY = y;
                }
            }
            return best;
        }

        private void ScrollTo(VisualElement e)
        {
            // Un cuadro después, con el diseño ya calculado (la pantalla puede estar recién abierta)
            e.schedule.Execute(() =>
            {
                if (e != current) return;
                // Se muestra entero el renglón que lo contiene (título incluido)
                // Por la jerarquía real: el padre lógico de un renglón es el ScrollView, no su contenedor
                for (VisualElement child = e; child.hierarchy.parent != null; child = child.hierarchy.parent)
                    if (child.hierarchy.parent.GetFirstAncestorOfType<ScrollView>() is ScrollView scroll
                        && child.hierarchy.parent == scroll.contentContainer)
                    {
                        Reveal(scroll, child);
                        return;
                    }
            });
        }

        private void Reveal(ScrollView scroll, VisualElement row)
        {
            Rect r = row.ChangeCoordinatesTo(scroll.contentContainer, new Rect(0f, 0f, row.layout.width, row.layout.height));
            float view = scroll.contentViewport.layout.height;
            float offset = scroll.scrollOffset.y, target = offset;
            // Entra entero con margen; si es más alto que la vista, se alinea arriba
            if (r.yMax + ScrollMargin > target + view) target = r.yMax + ScrollMargin - view;
            if (r.yMin - ScrollMargin < target) target = r.yMin - ScrollMargin;
            target = Mathf.Clamp(target, 0f, Mathf.Max(0f, scroll.contentContainer.layout.height - view));
            if (Mathf.Abs(target - offset) < 0.5f) return;
            scrolling = scroll;
            scrollFrom = offset;
            scrollTo = target;
            scrollStart = Time.unscaledTime;
        }

        private void AnimateScroll()
        {
            if (scrolling == null) return;
            float t = Mathf.Clamp01((Time.unscaledTime - scrollStart) / ScrollTime);
            scrolling.scrollOffset = new Vector2(scrolling.scrollOffset.x, Mathf.Lerp(scrollFrom, scrollTo, 1f - (1f - t) * (1f - t)));
            if (t >= 1f) scrolling = null;
        }

        private void Scroll(float amount)
        {
            if (Mathf.Abs(amount) < 0.2f || screen.Scope == null) return;
            ScrollView scroll = screen.Scope.Query<ScrollView>().Where(s => Usable(s)).First();
            if (scroll == null) return;
            scrolling = null;
            scroll.scrollOffset += new Vector2(0f, -amount * 900f * Time.unscaledDeltaTime);
        }
    }
}
