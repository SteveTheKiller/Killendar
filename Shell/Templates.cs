using System;
using System.Collections.Generic;
using KillerFamily.Controls;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Killendar.Models;

// Duplicate and templates (S15). Duplicate turns the open appointment into a new one; a template
// is an appointment's details kept in the calendar file under its title (EventStore.Templates.cs).
// Templates are used from the editor's Templates button and from the New button's right-click.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private void DuplicateAppointment_Click(object sender, RoutedEventArgs e) => _appointments.Duplicate();

        private void TemplatesBtn_Click(object sender, RoutedEventArgs e)
        {
            var menu = Controls.KillendarCards.Menu();
            menu.PlacementTarget = TemplatesBtn;
            menu.Placement = PlacementMode.Top;
            menu.Items.Add(Controls.KillendarCards.Header(menu, Loc("Str_TT_Templates")));
            var tiles = new List<CardTile> { new("\uE74E", Loc("Str_Tpl_Save"), null, () => _appointments.SaveTemplate()) };
            tiles.AddRange(TemplateTiles(EditorDay()));
            menu.Items.Add(Controls.KillendarCards.Grid(menu, tiles));
            menu.IsOpen = true;
        }

        /// <summary>The day the editor is on, for a template applied from inside it.</summary>
        private DateTime EditorDay() =>
            Features.AppointmentEditor.TryParseDate(FieldStartDate.Text ?? "",out var day) ? day.Date : _calendar.Anchor.Date;

        /// <summary>Two flyout tiles: New from template, with one row per template, and Delete
        /// template, with the same rows. With no templates both stay in place, dimmed, and say so.</summary>
        private List<CardTile> TemplateTiles(DateTime day)
        {
            var templates = _store.ListTemplates();
            string none = Loc("Str_Tpl_None");
            var use = new List<object>();
            foreach (var template in templates)
            {
                var item = new MenuItem { Header = template.Title };
                item.Click += (_, _) => _appointments.NewFromTemplate(template, day);
                use.Add(item);
            }
            var delete = new List<object>();
            foreach (var template in templates)
            {
                var item = new MenuItem { Header = template.Title };
                string name = template.Title;
                item.Click += (_, _) =>
                {
                    string? error = _store.DeleteTemplate(name);
                    if (error != null) { StatusText.Text = error; return; }
                    StatusText.Text = string.Format(Loc("Str_Status_TplDeleted"), name);
                    OfferTemplateUndo(template);
                };
                delete.Add(item);
            }
            bool any = templates.Count > 0;
            return
            [
                Controls.KillendarCards.Flyout("\uE8A5", Loc("Str_Tpl_NewFrom"), null, use) with { Hint = any ? null : none, Shown = Loc("Str_Card_ShownFromTemplate") },
                Controls.KillendarCards.Flyout("\uE74D", Loc("Str_Tpl_Delete"), null, delete) with { Hint = any ? null : none },
            ];
        }

        private CalendarEvent? _undoTemplate;
        private string _undoTemplateStatus = "";
        private System.Windows.Threading.DispatcherTimer? _undoTemplateTimer;

        /// <summary>Deleting a template asks nothing; instead the status bar offers an Undo for a
        /// while. It goes when the status line says something else, or after fifteen seconds.</summary>
        private void OfferTemplateUndo(CalendarEvent deleted)
        {
            _undoTemplate = deleted;
            _undoTemplateStatus = StatusText.Text ?? "";
            StatusUndoBtn.Visibility = Visibility.Visible;
            if (_undoTemplateTimer == null)
            {
                _undoTemplateTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
                _undoTemplateTimer.Tick += (_, _) => HideTemplateUndo();
                System.ComponentModel.DependencyPropertyDescriptor
                    .FromProperty(TextBlock.TextProperty, typeof(TextBlock))
                    .AddValueChanged(StatusText, (_, _) =>
                    {
                        if (_undoTemplate != null && (StatusText.Text ?? "") != _undoTemplateStatus) HideTemplateUndo();
                    });
            }
            _undoTemplateTimer.Stop();
            _undoTemplateTimer.Start();
        }

        private void HideTemplateUndo()
        {
            _undoTemplateTimer?.Stop();
            _undoTemplate = null;
            StatusUndoBtn.Visibility = Visibility.Collapsed;
        }

        private void StatusUndo_Click(object sender, RoutedEventArgs e)
        {
            var template = _undoTemplate;
            HideTemplateUndo();
            if (template == null) return;
            string? error = _store.SaveTemplate(template);
            if (error != null) { StatusText.Text = error; return; }
            StatusText.Text = string.Format(Loc("Str_Status_Restored"), template.Title);
        }

        /// <summary>The New button's right-click: start from a template on the day in view.</summary>
        private void InitTemplateMenu()
        {
            // An empty day's card offers New from template for its own date.
            Views.CalendarChrome.TemplateTileFor = day => TemplateTiles(day)[0];
            NewEventBtn.ContextMenu = Controls.KillendarCards.Menu();
            NewEventBtn.ContextMenuOpening += (_, e) =>
            {
                var menu = (ContextMenu)NewEventBtn.ContextMenu!;
                Controls.KillendarCards.Prepare(menu);
                menu.Items.Add(Controls.KillendarCards.Header(menu, Loc("Str_Tpl_NewFrom"), Killendar.Services.DateFormatManager.Format(_calendar.Anchor.Date)));
                menu.Items.Add(Controls.KillendarCards.Grid(menu, TemplateTiles(_calendar.Anchor.Date)));
            };
        }
    }
}
