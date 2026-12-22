// SPDX-License-Identifier: MIT
// «Змінюється сам» (BETA): відкритий варіант умови («Завантажити позначку», «Текст») і зміна правила.
// Окремий файл: видалення функції = видалити файл і виклики CondVariantSection / PickRule у WidgetPanel.cs.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BandFace.Faces;

namespace BandFace.Creator
{
    public partial class EditorView
    {
        void CondVariantSection(XNode w)
        {
            Add(Ui.Header(S.Get("cvAdd")));
            Add(Ui.Button(S.Get("cvMark"), () =>
            {
                var imgs = PickImages(false, 120, MaxImageSide);
                if (imgs != null && imgs.Count > 0) project.Edit(p => ConditionalElement.AddMark(p, w, imgs[0]));
            }, "PrimaryBtn"));
            Add(Ui.Button(S.Get("cvTextBtn"), () =>
            {
                var t = InputBox.Ask(Owner, S.Get("cvTextBtn"), S.Get("cvTextAsk"));
                if (!string.IsNullOrEmpty(t)) project.Edit(p => ConditionalElement.AddText(p, w, t));
            }));
            var items = w.All("Item").Where(i => !ConditionalElement.IsPlaceholder(i)).ToList();
            if (items.Count == 0) { Add(Ui.Note(S.Get("cvEmpty"))); return; }
            Add(Ui.Header(S.Get("cvContent") + " · " + items.Count));
            foreach (var it in items)
            {
                var item = it;
                Add(Card(project.ResourceRef(item.Str("ref")), S.Get("cvMarkItem"), "", false, null,
                    cm => Ui.MenuAdd(cm, S.Get("cvRemove"), "", () => project.Edit(p => ConditionalElement.RemoveItem(p, w, item)), true)));
            }
            Add(Ui.Note(S.Get("cvHint")));
        }

        /// <summary>«Змінити» правило слота: той самий вибір, що й при додаванні</summary>
        void PickRule(XNode slot)
        {
            var items = ConditionalElement.Presets.Select(id => new ChoiceBox.Item { Title = S.Get("cp_" + id), Sub = S.Get("cpc_" + id) }).ToList();
            items.Add(new ChoiceBox.Item { Title = S.Get("crItem"), Sub = S.Get("crItemSub") });
            int pi = ChoiceBox.Ask(Owner, S.Get("cpTitle"), items);
            if (pi == ConditionalElement.Presets.Length)
            {
                var rule = CustomRuleWindow.Ask(Owner, CustomRule.From(project, slot));
                if (rule != null) project.Edit(p => ConditionalElement.ReplaceRule(p, slot, null, rule));
            }
            else if (pi >= 0) { var id = ConditionalElement.Presets[pi]; project.Edit(p => ConditionalElement.ReplaceRule(p, slot, id, null)); }
        }
    }
}
