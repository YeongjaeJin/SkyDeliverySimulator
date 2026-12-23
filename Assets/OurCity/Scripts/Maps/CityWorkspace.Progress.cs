using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
        VisualElement modal;
        bool savingMap;

        VisualElement OpenModal(string title)
        {
            CloseModal();
            (root.focusController?.focusedElement as VisualElement)?.Blur();
            modal = new VisualElement();
            Fill(modal);
            modal.style.backgroundColor = new Color(0.04f, 0.09f, 0.12f, 0.72f);
            modal.style.alignItems = Align.Center;
            modal.style.justifyContent = Justify.Center;
            var card = Styled(new VisualElement { focusable = true }, "surface");
            card.style.width = 450;
            card.style.maxWidth = Length.Percent(94);
            modal.Add(card);
            root.Add(modal);
            Label(card, title, "title");
            card.Focus();
            return card;
        }

        void CloseModal()
        {
            modal?.RemoveFromHierarchy();
            modal = null;
        }

        void ShowAttempt(MapAttempt attempt, string title, Action cancel = null)
        {
            var card = OpenModal(title);
            var stage = Label(card, "");
            var elapsed = Label(card, "");
            var track = new VisualElement
            {
                style = { height = 8, overflow = Overflow.Hidden, backgroundColor = new Color(0.22f, 0.35f, 0.39f) }
            };
            card.Add(track);
            var fill = new VisualElement
            {
                style = { position = Position.Absolute, top = 0, bottom = 0, backgroundColor = new Color(0.40f, 0.88f, 0.73f) }
            };
            track.Add(fill);
            if (cancel != null)
            {
                Button cancelButton = null;
                cancelButton = Button(card, "Cancel", () =>
                {
                    cancelButton.SetEnabled(false);
                    cancel();
                });
            }
            void Refresh()
            {
                var info = attempt.Progress();
                if (info.total > 0)
                {
                    stage.text = $"{info.message} · {info.done}/{info.total}";
                    fill.style.left = 0;
                    fill.style.width = Length.Percent(100f * info.done / info.total);
                }
                else
                {
                    stage.text = info.done > 0 ? $"{info.message} · {info.done} processed" : info.message;
                    fill.style.left = Length.Percent(info.ms % 1400 / 1400f * 72f);
                    fill.style.width = Length.Percent(28);
                }
                elapsed.text = $"{info.ms / 1000}s elapsed";
            }
            Refresh();
            card.schedule.Execute(Refresh).Every(125);
        }

        // The overlay has a chance to render before starting synchronous Unity work.
        async Awaitable ShowBeforeWork()
        {
            await Awaitable.EndOfFrameAsync(destroyCancellationToken);
            await Awaitable.NextFrameAsync(destroyCancellationToken);
        }

        void ConfirmPartialSave(VisualElement panel)
        {
            var attempt = new MapAttempt("save", "Confirming partial save");
            attempt.Stage("confirmation", "Confirming partial save");
            attempt.MapResult(previewRecord);
            panel.SetEnabled(false);
            var card = OpenModal("Save Partial Map?");
            Label(card, "Building coverage is incomplete or unverified. The warning will be saved with this map.", "error");
            var row = Row();
            card.Add(row);
            Button(row, "Cancel Save", () =>
            {
                attempt.Confirmed();
                attempt.Finish("confirmation_cancelled");
                CloseModal();
                panel.SetEnabled(true);
            });
            Button(row, "Save Partial Map", () =>
            {
                attempt.Confirmed();
                SaveOnline(panel, attempt);
            });
        }
    }
}
