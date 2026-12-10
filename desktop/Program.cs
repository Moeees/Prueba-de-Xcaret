using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using System.Drawing;
using System.Security.Cryptography;
using Valet;

static class Program
{
    internal static string DataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ValetXcaretExperimental");

    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        try
        {
            using var service = new ValetService(DataDirectory, secret => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), null, DataProtectionScope.CurrentUser)), encrypted => Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null, DataProtectionScope.CurrentUser)));
            if (service.RestoredBackup)
                MessageBox.Show("Se recuperó la última copia del almacén local. Revise los movimientos más recientes.", "Valet Experimental", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            using var form = new ValetForm(service);
            Application.Run(form);
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Valet Experimental", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

class ValetForm : Form
{
    readonly ValetService service;
    Snapshot data = new([], []);
    readonly TabControl tabs = new()
    {
        Dock = DockStyle.Fill,
        Appearance = TabAppearance.FlatButtons,
        ItemSize = new Size(0, 1),
        SizeMode = TabSizeMode.Fixed
    };
    readonly FlowLayoutPanel nav = new()
    {
        Dock = DockStyle.Left,
        Width = 190,
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        BackColor = Color.FromArgb(43, 56, 49),
        Padding = new Padding(8)
    };
    string role = "", user = "";
    bool rootAccount, recoveryAccount, canDelete;
    readonly TextBox loginName = new()
    {
        Width = 360,
        MaxLength = 12
    }, loginPassword = new()
    {
        Width = 360,
        MaxLength = 256,
        UseSystemPasswordChar = true
    };
    readonly Label loginError = new()
    {
        Width = 370,
        Height = 40,
        ForeColor = Color.Firebrick
    };
    readonly Label loginConnection = new()
    {
        Width = 370,
        Height = 36,
        Text = "Almacenamiento local. Estaciones disponibles en la edición empresarial."
    };
    readonly TextBox mapSearch = new()
    {
        Width = 145
    };
    readonly ComboBox mapZoom = Combo("100%", "75%", "125%");
    readonly List<Button> navItems = new();
    int historyPage = 0;
    readonly Label accountLabel = new()
    {
        AutoSize = true,
        ForeColor = Color.White
    };
    readonly List<Button> adminButtons = new();
    readonly List<Action> clearPrivate = new();
    readonly Panel locked = new()
    {
        Dock = DockStyle.Fill,
        BackColor = Color.FromArgb(247, 243, 235)
    };
    Panel footer = new();
    readonly FlowLayoutPanel dashboard = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        Padding = new Padding(24),
        BackColor = Color.FromArgb(247, 243, 235)
    };
    int generation;
    bool switching;
    CancellationTokenSource sessionCancel = new();
    bool SignedIn => !string.IsNullOrEmpty(user);

    bool Current(int g) => g == generation && SignedIn;
    readonly Label status = new()
    {
        Dock = DockStyle.Top,
        Height = 36,
        Text = "Sesión cerrada",
        Padding = new Padding(12, 8, 0, 0)
    };
    readonly DataGridView grid = Grid(), summary = Grid(), parking = Grid();
    readonly FlowLayoutPanel map = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        Padding = new Padding(12),
        BackColor = Color.FromArgb(247, 243, 235)
    };
    readonly ComboBox mapSection = Combo("Todas"), mapState = Combo("Todos", "Libres", "Ocupados");
    string mapSignature = "";
    static readonly Color Ink = Color.FromArgb(43, 56, 49), Sand = Color.FromArgb(247, 243, 235), Clay = Color.FromArgb(149, 76, 53);
    static string TutorialFile => Path.Combine(Program.DataDirectory, "tutorial.done");

    readonly Dictionary<string, TextBox> filters = new(), entry = new();
    readonly ComboBox state = Combo("Todos", "Ocupados", "Retirados", "Cancelados"), order = Combo("Entrada reciente", "Entrada antigua", "Salida reciente", "Folio"), section = Combo("Todas");
    readonly ComboBox spot = Combo(), kind = Combo("delantero", "trasero", "accesible");
    readonly DateTimePicker inFrom = DateField(), inTo = DateField(), outFrom = DateField(), outTo = DateField();
    readonly Label count = new()
    {
        AutoSize = true
    };
    readonly TextBox spotId = new(), spotSection = new();
    readonly Label totals = new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", 18)
    };
    readonly System.Windows.Forms.Timer timer = new()
    {
        Interval = 8000
    };
    static DataGridView Grid() => new()
    {
        BorderStyle = BorderStyle.None,
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
        GridColor = Color.FromArgb(230, 225, 216),
        EnableHeadersVisualStyles = false,
        ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(43, 56, 49),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10, FontStyle.Bold)
        },
        AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(248, 246, 241)
        },
        RowTemplate =
        {
            Height = 34
        },
        Dock = DockStyle.Fill,
        ReadOnly = true,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        RowHeadersVisible = false,
        BackgroundColor = Color.White
    };
    static ComboBox Combo(params string[] values)
    {
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 155
        };
        c.Items.AddRange(values);
        if (values.Length > 0)
            c.SelectedIndex = 0;
        return c;
    }

    static DateTimePicker DateField() => new()
    {
        Format = DateTimePickerFormat.Short,
        ShowCheckBox = true,
        Checked = false,
        Width = 140
    };
    static FlowLayoutPanel Flow() => new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        WrapContents = true,
        Padding = new Padding(8)
    };
    static void Field(FlowLayoutPanel p, string label, Control c)
    {
        var box = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(5)
        };
        box.Controls.Add(new Label { Text = label, AutoSize = true });
        c.Width = Math.Max(c.Width, 145);
        box.Controls.Add(c);
        p.Controls.Add(box);
    }

    static Button Button(string label, Action fn)
    {
        var b = new Button
        {
            Text = label,
            AutoSize = true,
            Height = 36,
            Margin = new Padding(5),
            FlatStyle = FlatStyle.Flat,
            BackColor = Ink,
            ForeColor = Color.White,
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) => fn();
        return b;
    }

    TabPage Page(string title)
    {
        var t = new TabPage(title)
        {
            Padding = new Padding(10),
            BackColor = Sand,
            ForeColor = Ink
        };
        tabs.TabPages.Add(t);
        var b = Button(title, () =>
        {
            if (SignedIn && (!(title == "Usuarios" || title == "Autorizaciones" || title == "Auditoría" || title == "Configurar") || role == "admin"))
                tabs.SelectedTab = t;
        });
        b.AutoSize = false;
        b.Width = 170;
        b.Height = 42;
        b.TextAlign = ContentAlignment.MiddleLeft;
        b.Padding = new Padding(10, 0, 0, 0);
        b.Text = (title switch
        {
            "Resumen" => "▦",
            "Registrar entrada" => "+",
            "Cajones" => "▣",
            "Historial" => "≡",
            "Configurar" => "⚙",
            "Usuarios" => "♙",
            "Autorizaciones" => "✓",
            "Auditoría" => "◎",
            _ => "·"
        }) + "  " + title;
        nav.Controls.Add(b);
        navItems.Add(b);
        b.Tag = b.Text;
        tabs.SelectedIndexChanged += (_, _) => b.BackColor = tabs.SelectedTab == t ? Clay : Ink;
        if (title == "Usuarios" || title == "Autorizaciones" || title == "Auditoría" || title == "Configurar")
            adminButtons.Add(b);
        return t;
    }

    public ValetForm(ValetService service)
    {
        this.service = service;
        Text = "Valet Xcaret Arte · v0.5.5 Local Experimental";
        Width = 1350;
        Height = 850;
        MinimumSize = new Size(850, 600);
        Font = new Font("Segoe UI", 10);
        BackColor = Sand;
        ForeColor = Ink;
        Controls.Add(tabs);
        Controls.Add(nav);
        nav.Controls.Add(new Label { Text = "XCARET ARTE\nVALET PARKING", ForeColor = Color.White, Font = new Font("Georgia", 16), Width = 170, Height = 90, TextAlign = ContentAlignment.MiddleCenter });
        nav.Controls.Add(accountLabel);
        nav.Controls.Add(Button("☰  Menú", () =>
        {
            bool small = nav.Width > 100;
            nav.Width = small ? 65 : 190;
            accountLabel.Visible = !small;
            foreach (var b in navItems)
            {
                b.Width = small ? 46 : 170;
                b.Text = small ? ((string)b.Tag!).Split(' ')[0] : (string)b.Tag!;
                b.AccessibleName = (string)b.Tag!;
            }
        }));
        footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            BackColor = Sand
        };
        var help = Button("?  Tutorial de uso", () => Tutorial());
        help.Dock = DockStyle.Right;
        help.Width = 180;
        footer.Controls.Add(help);
        var security = Button("Verificación en dos pasos", () => Safe(EnableOtp));
        security.Dock = DockStyle.Right;
        footer.Controls.Add(security);
        Controls.Add(footer);
        Controls.Add(status);
        status.BackColor = Ink;
        status.ForeColor = Color.White;
        var dash = Page("Resumen");
        dash.Controls.Add(dashboard);
        var ep = Page("Registrar entrada");
        var ef = Flow();
        ef.Dock = DockStyle.Fill;
        ef.AutoScroll = true;
        var entryHeading = new Label
        {
            Text = "Datos del vehículo",
            Font = new Font("Georgia", 24),
            AutoSize = true,
            Margin = new Padding(10, 15, 10, 20)
        };
        ef.Controls.Add(entryHeading);
        ef.SetFlowBreak(entryHeading, true);
        Field(ef, "Cajón disponible", spot);
        ef.Controls.Add(new Label { Text = "El programa asignará el folio automáticamente.", AutoSize = true, Padding = new Padding(8) });
        foreach (var(k, l)in new[]
        {
            ("model", "Modelo"),
            ("plates", "Placas"),
            ("color", "Color"),
            ("suite", "Suite"),
            ("guest", "Huésped"),
            ("damage", "Daños / sin daños"),
            ("notes", "Observaciones")
        }

        )
        {
            var t = new TextBox
            {
                Width = 260,
                BorderStyle = BorderStyle.FixedSingle
            };
            entry[k] = t;
            Field(ef, l, t);
            if (k == "plates" || k == "color" || k == "guest")
                ef.SetFlowBreak(ef.Controls[ef.Controls.Count - 1], true);
        }

        ef.Controls.Add(Button("Guardar entrada", () => Safe(() =>
        {
            var b = entry.ToDictionary(x => x.Key, x => x.Value.Text.Trim());
            b["spot"] = spot.Text;
            service.RegisterEntry(new(b["spot"], b["model"], b["plates"], b["color"], b["suite"], b["guest"], b["damage"], b["notes"]));
            foreach (var x in entry.Values)
                x.Clear();
            LoadParking();
            tabs.SelectedIndex = 3;
        })));
        ep.Controls.Add(ef);
        var pp = Page("Cajones");
        pp.Controls.Add(map);
        var pb = Flow();
        Field(pb, "Sección / piso", mapSection);
        Field(pb, "Disponibilidad", mapState);
        Field(pb, "Buscar cajón", mapSearch);
        Field(pb, "Zoom", mapZoom);
        mapSearch.TextChanged += (_, _) => RenderMap();
        mapZoom.SelectedIndexChanged += (_, _) =>
        {
            mapSignature = "";
            RenderMap();
        };
        pb.Controls.Add(new Label { Text = "Verde: libre · terracota: ocupado · azul: delantero · amarillo: trasero\nDistribución esquemática, no plano físico.", AutoSize = true, Margin = new Padding(12) });
        pp.Controls.Add(pb);
        mapSection.SelectedIndexChanged += (_, _) => RenderMap();
        mapState.SelectedIndexChanged += (_, _) => RenderMap();
        var hp = Page("Historial");
        hp.Controls.Add(grid);
        var f = Flow();
        foreach (var(k, l)in new[]
        {
            ("all", "Búsqueda general"),
            ("folio", "Folio"),
            ("plates", "Placas"),
            ("guest", "Huésped"),
            ("suite", "Suite"),
            ("spot", "Cajón"),
            ("model", "Modelo"),
            ("color", "Color"),
            ("employee", "Empleado entrada"),
            ("releasedBy", "Empleado salida")
        }

        )
        {
            var t = new TextBox
            {
                Width = 145
            };
            filters[k] = t;
            Field(f, l, t);
            t.TextChanged += (_, _) => RenderHistory();
        }

        Field(f, "Estado", state);
        Field(f, "Sección", section);
        Field(f, "Orden", order);
        Field(f, "Entrada desde", inFrom);
        Field(f, "Entrada hasta", inTo);
        Field(f, "Salida desde", outFrom);
        Field(f, "Salida hasta", outTo);
        foreach (var c in new[]
        {
            state,
            section,
            order
        }

        )
            c.SelectedIndexChanged += (_, _) => RenderHistory();
        foreach (var c in new[]
        {
            inFrom,
            inTo,
            outFrom,
            outTo
        }

        )
            c.ValueChanged += (_, _) => RenderHistory();
        f.Controls.Add(Button("Limpiar", () =>
        {
            foreach (var t in filters.Values)
                t.Clear();
            foreach (var d in new[]
            {
                inFrom,
                inTo,
                outFrom,
                outTo
            }

            )
                d.Checked = false;
            state.SelectedIndex = 0;
            section.SelectedIndex = 0;
            order.SelectedIndex = 0;
            RenderHistory();
        }));
        f.Controls.Add(Button("Detalle / salida", () => Safe(Details)));
        f.Controls.Add(Button("Exportar CSV", async () => await Safe(Export)));
        f.Controls.Add(Button("Anterior", () =>
        {
            historyPage = Math.Max(0, historyPage - 1);
            RenderHistory();
        }));
        f.Controls.Add(Button("Siguiente", () =>
        {
            if ((historyPage + 1) * 100 < Matching().Count())
                historyPage++;
            RenderHistory();
        }));
        f.Controls.Add(count);
        hp.Controls.Add(f);
        var cp = Page("Configurar");
        var cf = Flow();
        cf.Dock = DockStyle.Fill;
        cf.Controls.Add(new Label { Text = "Las estaciones de trabajo y las conexiones de red pertenecen a la edición empresarial.", AutoSize = true });
        Field(cf, "Nuevo cajón", spotId);
        Field(cf, "Sección", spotSection);
        Field(cf, "Tipo", kind);
        cf.Controls.Add(Button("Agregar cajón", () => Safe(() =>
        {
            var saved = spotId.Text.Trim().ToUpperInvariant();
            service.AddSpot(spotId.Text, spotSection.Text, kind.Text);
            spotId.Clear();
            LoadParking();
            MessageBox.Show(this, "El cajón " + saved + " se agregó correctamente.", "Cajón registrado", MessageBoxButtons.OK, MessageBoxIcon.Information);
            spotId.Focus();
        })));
        cp.Controls.Add(cf);
        BuildSecurityPages();
        nav.Controls.Add(Button("Cerrar sesión", ClearSession));
        SetColumns(grid, "Cajón", "Folio", "Modelo", "Placas", "Suite", "Huésped", "Entrada", "Salida", "Estado");
        SetColumns(summary, "Sección", "Total", "Ocupados", "Libres");
        SetColumns(parking, "Cajón", "Sección", "Tipo", "Estado", "Folio");
        var exitPage = Page("Registrar salida");
        var exitFlow = Flow();
        exitFlow.Dock = DockStyle.Fill;
        var exitSearch = new TextBox
        {
            Width = 320
        };
        var exitGrid = Grid();
        SetColumns(exitGrid, "Folio", "Placas", "Modelo", "Cajón");
        exitPage.Controls.Add(exitGrid);
        Field(exitFlow, "Buscar vehículo activo por placas o folio", exitSearch);
        exitFlow.Dock = DockStyle.Top;
        void LoadExits()
        {
            exitGrid.Rows.Clear();
            foreach (var v in data.visits.Where(IsActive).Where(v => Has(v.plates, exitSearch.Text) || Has(v.folio, exitSearch.Text)).Take(200))
            {
                int i = exitGrid.Rows.Add(v.folio, v.plates, v.model, v.spot);
                exitGrid.Rows[i].Tag = v.id;
            }
        }

        exitSearch.TextChanged += (_, _) => LoadExits();
        tabs.SelectedIndexChanged += (_, _) =>
        {
            if (tabs.SelectedTab == exitPage)
                LoadExits();
        };
        clearPrivate.Add(() =>
        {
            exitSearch.Clear();
            exitGrid.Rows.Clear();
        });
        exitFlow.Controls.Add(Button("Actualizar", () => Safe(() =>
        {
            LoadParking();
            LoadExits();
        })));
        exitFlow.Controls.Add(Button("Detalle / registrar salida", () => Safe(() =>
        {
            if (exitGrid.CurrentRow?.Tag is string id)
            {
                var v = data.visits.FirstOrDefault(v => v.id == id && IsActive(v));
                if (v != null)
                    ShowVisit(v);
            }
        })));
        exitPage.Controls.Add(exitFlow);
        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
                Safe(Details);
        };
        BuildLockScreen();
        ClearSession();
        timer.Tick += (_, _) =>
        {
            if (SignedIn)
                Safe(() =>
                {
                    service.CurrentUser();
                });
        };
        Shown += (_, _) =>
        {
            if (service.RequiresSetup)
                loginError.Text = "Configure el administrador principal para comenzar.";
        };
        FormClosed += (_, _) =>
        {
            timer.Dispose();
            sessionCancel.Cancel();
            sessionCancel.Dispose();
            service.Logout();
        };
    }

    static void SetColumns(DataGridView g, params string[] names)
    {
        foreach (var n in names)
            g.Columns.Add(n, n);
    }

    void Safe(Action action)
    {
        try
        {
            action();
        }
        catch (SessionExpiredException error)
        {
            ClearSession();
            loginError.Text = error.Message;
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, "Valet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    async Task Safe(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (SessionExpiredException error)
        {
            ClearSession();
            loginError.Text = error.Message;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            MessageBox.Show(this, error.Message, "Valet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void Connect()
    {
        if (switching)
            return;
        switching = true;
        loginError.Text = "";
        try
        {
            if (service.RequiresSetup)
            {
                var initial = PasswordReset("1 · Administrador del sistema (contraseña inicial)");
                if (initial is null)
                    return;
                service.Setup(initial);
                loginName.Text = "1";
                loginError.Text = "Cuenta activada. Inicie sesión con su contraseña inicial.";
                loginPassword.Focus();
                return;
            }

            var code = loginName.Text.Trim();
            var password = loginPassword.Text;
            loginPassword.Clear();
            if ((code != "1" && !NumericCode(code)) || password.Length == 0)
                throw new InvalidOperationException("Introduzca su clave numérica y contraseña.");
            string? otp = null, replacement = null;
            var result = service.Login(code, password);
            if (result.Step == LoginStep.Otp)
            {
                otp = Ask("Código de seis dígitos del autenticador");
                if (otp is null)
                    return;
                result = service.Login(code, password, otp: otp.Trim());
            }

            if (result.Step == LoginStep.ChangePassword)
            {
                MessageBox.Show(this, "Debe sustituir la contraseña inicial antes de acceder al sistema.", "Primer acceso");
                replacement = PasswordReset(code);
                if (replacement is null)
                    return;
                result = service.Login(code, password, replacement, otp?.Trim());
            }

            var account = result.User ?? throw new InvalidOperationException("Autenticación incompleta.");
            user = account.Id;
            role = account.Role;
            rootAccount = account.Root;
            recoveryAccount = account.Recovery;
            canDelete = account.CanDelete;
            accountLabel.MaximumSize = new Size(172, 0);
            accountLabel.Text = account.Code + " · " + account.DisplayName + "\n" + RoleLabel(role);
            foreach (var button in adminButtons)
                button.Visible = role == "admin";
            LoadParking();
            locked.Visible = false;
            tabs.Visible = true;
            nav.Visible = true;
            footer.Visible = true;
            tabs.SelectedIndex = 0;
            timer.Start();
            if (!File.Exists(TutorialFile))
                Tutorial();
        }
        catch (Exception error)
        {
            if (SignedIn)
                ClearSession();
            loginError.Text = error.Message;
        }
        finally
        {
            switching = false;
            loginPassword.Clear();
        }
    }

    void BuildLockScreen()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 440));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 500));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(28),
            BackColor = Color.White,
            AutoScroll = true
        };
        panel.Controls.Add(new Label { Text = "XCARET ARTE", Font = new Font("Georgia", 26), ForeColor = Ink, Width = 370, Height = 58, TextAlign = ContentAlignment.MiddleCenter });
        panel.Controls.Add(new Label { Text = "VALET PARKING · Iniciar sesión", Width = 370, Height = 36, TextAlign = ContentAlignment.MiddleCenter });
        DigitsOnly(loginName);
        Field(panel, "Usuario", loginName);
        Field(panel, "Contraseña", loginPassword);
        var show = new CheckBox
        {
            Text = "Mostrar contraseña",
            AutoSize = true
        };
        show.CheckedChanged += (_, _) => loginPassword.UseSystemPasswordChar = !show.Checked;
        panel.Controls.Add(show);
        clearPrivate.Add(() => show.Checked = false);
        var login = Button(service.RequiresSetup ? "Configurar administrador" : "Iniciar sesión", () =>
        {
            Connect();
            if (!service.RequiresSetup)
                panel.Controls.OfType<Button>().First().Text = "Iniciar sesión";
        });
        login.Width = 370;
        login.AutoSize = false;
        panel.Controls.Add(login);
        loginName.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                loginPassword.Focus();
            }
        };
        loginPassword.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                login.PerformClick();
            }
        };
        panel.Controls.Add(loginError);
        panel.Controls.Add(loginConnection);
        layout.Controls.Add(panel, 1, 1);
        locked.Controls.Add(layout);
        Controls.Add(locked);
        locked.BringToFront();
    }

    void RenderDashboard()
    {
        dashboard.SuspendLayout();
        while (dashboard.Controls.Count > 0)
            dashboard.Controls[0].Dispose();
        var title = new Label
        {
            Text = "Resumen operativo",
            Font = new Font("Georgia", 24),
            ForeColor = Ink,
            AutoSize = true,
            Margin = new Padding(5, 5, 5, 20)
        };
        dashboard.Controls.Add(title);
        dashboard.SetFlowBreak(title, true);
        int total = data.spots.Length, occupied = data.visits.Count(IsActive), cancelled = data.visits.Count(v => Date(v.cancelled)?.Date == DateTime.Today);
        foreach (var item in new[]
        {
            ("Capacidad", total.ToString()),
            ("Ocupados", occupied.ToString()),
            ("Disponibles", (total - occupied).ToString()),
            ("Salidas hoy", data.visits.Count(v => Date(v.@out)?.Date == DateTime.Today && string.IsNullOrEmpty(v.cancelled)).ToString()),
            ("Cancelados hoy", cancelled.ToString()),
            ("Ocupación", total == 0 ? "0%" : ((double)occupied / total).ToString("P0"))
        }

        )
        {
            var card = new Panel
            {
                Width = 185,
                Height = 112,
                BackColor = Color.White,
                Margin = new Padding(5, 0, 10, 15)
            };
            card.Controls.Add(new Label { Text = item.Item1, Location = new Point(14, 12), AutoSize = true, ForeColor = Ink });
            card.Controls.Add(new Label { Text = item.Item2, Location = new Point(12, 39), AutoSize = true, Font = new Font("Georgia", 27), ForeColor = Clay });
            dashboard.Controls.Add(card);
        }

        if (dashboard.Controls.Count > 0)
            dashboard.SetFlowBreak(dashboard.Controls[dashboard.Controls.Count - 1], true);
        var sections = new FlowLayoutPanel
        {
            Width = 620,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White,
            Padding = new Padding(16),
            Margin = new Padding(5, 5, 15, 15)
        };
        sections.Controls.Add(new Label { Text = "Ocupación por sección", Font = new Font("Georgia", 17), AutoSize = true, Margin = new Padding(4, 4, 4, 12) });
        foreach (var g in data.spots.GroupBy(x => x.section).OrderBy(x => x.Key))
        {
            int n = data.visits.Count(v => IsActive(v) && g.Any(x => x.id == v.spot));
            sections.Controls.Add(new Label { Text = $"Sección {g.Key}   ·   {n} de {g.Count()} ocupados", AutoSize = true });
            var p = new ProgressBar
            {
                Width = 550,
                Height = 12,
                Maximum = g.Count(),
                Value = Math.Min(n, g.Count()),
                Margin = new Padding(4, 2, 4, 12)
            };
            sections.Controls.Add(p);
        }

        var ring = new Panel
        {
            Width = 190,
            Height = 190,
            BackColor = Color.White
        };
        ring.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var gray = new Pen(Color.FromArgb(225, 221, 211), 18);
            using var green = new Pen(Clay, 18);
            e.Graphics.DrawEllipse(gray, 25, 25, 140, 140);
            if (total > 0 && occupied > 0)
                e.Graphics.DrawArc(green, 25, 25, 140, 140, -90, Math.Min(360, 360f * occupied / total));
            using var font = new Font("Georgia", 24);
            using var brush = new SolidBrush(Ink);
            var txt = total == 0 ? "0%" : ((double)occupied / total).ToString("P0");
            var size = e.Graphics.MeasureString(txt, font);
            e.Graphics.DrawString(txt, font, brush, (190 - size.Width) / 2, (190 - size.Height) / 2);
        };
        dashboard.Controls.Add(ring);
        dashboard.Controls.Add(sections);
        var quick = new FlowLayoutPanel
        {
            Width = 240,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White,
            Padding = new Padding(14)
        };
        quick.Controls.Add(new Label { Text = "Accesos rápidos", Font = new Font("Georgia", 16), AutoSize = true });
        foreach (var item in new[]
        {
            ("Registrar entrada", 1),
            ("Ver cajones", 2),
            ("Buscar vehículo", 3)
        }

        )
        {
            var b = Button(item.Item1, () => tabs.SelectedIndex = item.Item2);
            b.AutoSize = false;
            b.Width = 205;
            quick.Controls.Add(b);
        }

        dashboard.Controls.Add(quick);
        dashboard.SetFlowBreak(quick, true);
        var recent = new FlowLayoutPanel
        {
            Width = 650,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            BackColor = Color.White,
            Padding = new Padding(15)
        };
        recent.Controls.Add(new Label { Text = "Movimientos recientes", Font = new Font("Georgia", 16), AutoSize = true });
        foreach (var v in data.visits.OrderByDescending(v => Date(v.@out) ?? Date(v.@in)).Take(5))
            recent.Controls.Add(new Label { Text = v.folio + " · " + v.plates + " · " + VisitState(v), AutoSize = true });
        dashboard.Controls.Add(recent);
        dashboard.ResumeLayout();
    }

    void ClearSession()
    {
        service.Logout();
        generation++;
        timer.Stop();
        sessionCancel.Cancel();
        sessionCancel.Dispose();
        sessionCancel = new();
        role = "";
        user = "";
        rootAccount = false;
        recoveryAccount = false;
        canDelete = false;
        loginName.Clear();
        loginPassword.Clear();
        loginError.Text = "";
        data = new([], []);
        accountLabel.Text = "Sin sesión";
        status.Text = "Sesión cerrada";
        tabs.Visible = false;
        nav.Visible = false;
        footer.Visible = false;
        locked.Visible = true;
        locked.BringToFront();
        foreach (var button in adminButtons)
            button.Visible = false;
        tabs.SelectedIndex = 0;
        foreach (var reset in clearPrivate)
            reset();
        foreach (var field in entry.Values.Concat(filters.Values))
            field.Clear();
        spotId.Clear();
        spotSection.Clear();
        mapSearch.Clear();
        historyPage = 0;
        state.SelectedIndex = 0;
        order.SelectedIndex = 0;
        mapState.SelectedIndex = 0;
        foreach (var date in new[]
        {
            inFrom,
            inTo,
            outFrom,
            outTo
        }

        )
            date.Checked = false;
        foreach (Form child in OwnedForms.ToArray())
            child.Close();
        Render();
    }

    void LoadParking()
    {
        data = service.ReadParking();
        status.Text = "Modo local · sesión activa";
        Render();
    }

    void Render()
    {
        var used = data.visits.Where(v => IsActive(v)).ToDictionary(v => v.spot);
        totals.Text = $"Total: {data.spots.Length}   Ocupados: {used.Count}   Libres: {data.spots.Length - used.Count}";
        RenderDashboard();
        summary.Rows.Clear();
        foreach (var s in data.spots.GroupBy(x => x.section))
        {
            var n = s.Count(x => used.ContainsKey(x.id));
            summary.Rows.Add(s.Key, s.Count(), n, s.Count() - n);
        }

        parking.Rows.Clear();
        foreach (var s in data.spots)
        {
            var v = used.GetValueOrDefault(s.id);
            var i = parking.Rows.Add(s.id, s.section, s.kind, v == null ? "Libre" : "Ocupado", v?.folio);
            parking.Rows[i].DefaultCellStyle.BackColor = v == null ? Color.Honeydew : Color.MistyRose;
        }

        var old = spot.Text;
        spot.Items.Clear();
        spot.Items.AddRange(data.spots.Where(s => !used.ContainsKey(s.id)).Select(s => s.id).ToArray());
        if (spot.Items.Contains(old))
            spot.SelectedItem = old;
        else if (spot.Items.Count > 0)
            spot.SelectedIndex = 0;
        var selected = section.Text;
        section.Items.Clear();
        section.Items.Add("Todas");
        section.Items.AddRange(data.spots.Select(s => s.section).Distinct().Order().ToArray());
        section.SelectedItem = section.Items.Contains(selected) ? selected : "Todas";
        var ms = mapSection.Text;
        var options = new[]
        {
            "Todas"
        }.Concat(data.spots.Select(x => x.section).Distinct().Order()).ToArray();
        if (!mapSection.Items.Cast<string>().SequenceEqual(options))
        {
            mapSection.Items.Clear();
            mapSection.Items.AddRange(options);
            mapSection.SelectedItem = mapSection.Items.Contains(ms) ? ms : "Todas";
        }

        RenderMap();
        RenderHistory();
    }

    void RenderMap()
    {
        var used = data.visits.Where(v => IsActive(v)).GroupBy(v => v.spot).ToDictionary(g => g.Key, g => g.First());
        var list = data.spots.Where(s => Has(s.id, mapSearch.Text)).Where(s => (mapSection.Text == "Todas" || mapSection.Text == "" || s.section == mapSection.Text) && (mapState.Text == "Todos" || mapState.Text == "" || (mapState.Text == "Libres" ? !used.ContainsKey(s.id) : used.ContainsKey(s.id)))).OrderBy(s => s.section).ThenBy(s => s.id).ToArray();
        var signature = JsonSerializer.Serialize(list.Select(x => new { x.id, x.section, x.kind, visit = used.GetValueOrDefault(x.id)?.id, folio = used.GetValueOrDefault(x.id)?.folio }));
        if (signature == mapSignature)
            return;
        mapSignature = signature;
        map.SuspendLayout();
        while (map.Controls.Count > 0)
            map.Controls[0].Dispose();
        if (list.Length == 0)
            map.Controls.Add(new Label { Text = "No hay cajones para mostrar. Agregue cajones en Configurar.", AutoSize = true });
        foreach (var group in list.GroupBy(x => x.section))
        {
            var heading = new Label
            {
                Text = "SECCIÓN " + group.Key,
                Font = new Font("Georgia", 15, FontStyle.Bold),
                AutoSize = true,
                Margin = new Padding(8, 18, 8, 8)
            };
            map.Controls.Add(heading);
            map.SetFlowBreak(heading, true);
            foreach (var slot in group)
            {
                var occupied = used.GetValueOrDefault(slot.id);
                var tile = Button("", () => Safe(() =>
                {
                    service.CurrentUser();
                    var latest = data.visits.FirstOrDefault(v => v.spot == slot.id && IsActive(v));
                    if (latest != null)
                    {
                        ShowVisit(latest);
                        return;
                    }

                    if (!spot.Items.Contains(slot.id))
                    {
                        LoadParking();
                        if (!spot.Items.Contains(slot.id))
                            throw new Exception("El cajón ya no está disponible.");
                    }

                    tabs.SelectedIndex = 1;
                    spot.SelectedItem = slot.id;
                }));
                tile.AutoSize = false;
                var factor = mapZoom.SelectedIndex == 1 ? 0.75 : mapZoom.SelectedIndex == 2 ? 1.25 : 1;
                tile.Size = new Size((int)(140 * factor), (int)(88 * factor));
                tile.Text = slot.id + "\n" + (occupied == null ? "LIBRE" : "OCUPADO · " + occupied.folio) + "\n" + slot.kind;
                tile.BackColor = occupied == null ? Color.FromArgb(220, 235, 218) : Color.FromArgb(242, 215, 203);
                tile.ForeColor = Ink;
                tile.FlatAppearance.BorderSize = 3;
                tile.FlatAppearance.BorderColor = slot.kind == "trasero" ? Color.Goldenrod : slot.kind == "accesible" ? Color.Teal : Color.SteelBlue;
                tile.AccessibleName = slot.id + " " + (occupied == null ? "Libre" : "Ocupado");
                map.Controls.Add(tile);
            }

            if (map.Controls.Count > 0)
                map.SetFlowBreak(map.Controls[map.Controls.Count - 1], true);
        }

        map.ResumeLayout();
    }

    void Tutorial()
    {
        string[] titles =
        {
            "Bienvenido a Valet Xcaret Arte",
            "Configure el estacionamiento",
            "Registre una entrada",
            "Explore el mapa",
            "Busque y entregue vehículos",
            "Consulte reportes"
        };
        string[] descriptions =
        {
            "Este recorrido explica cómo usar el sistema. Utilice datos ficticios durante las pruebas.",
            "Abra Configurar y agregue cada cajón con su código, sección y tipo. No invente posiciones reales.",
            "Seleccione un cajón libre, complete modelo y daños; el folio y empleado se asignan automáticamente. Guarde la entrada.",
            "En Cajones, filtre por sección o disponibilidad. Pulse un cajón libre para registrar una entrada; pulse uno ocupado para ver su vehículo.",
            "En Historial, combine filtros de fechas, folio y placas. Abra el detalle y confirme la salida únicamente después de verificar el ticket y autorización.",
            "Exporte los resultados filtrados a CSV. La conexión entre equipos pertenece a la edición empresarial. Puede repetir este tutorial desde la esquina inferior derecha."
        };
        int step = 0;
        using var d = new Form
        {
            Text = "Guía de bienvenida",
            Width = 690,
            Height = 370,
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Sand,
            ForeColor = Ink,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };
        var title = new Label
        {
            Dock = DockStyle.Top,
            Height = 78,
            Font = new Font("Georgia", 20),
            Padding = new Padding(22),
            ForeColor = Clay
        };
        var body = new Label
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12),
            Padding = new Padding(24),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 62,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8)
        };
        Button? next = null, prev = null;
        void Update()
        {
            title.Text = titles[step];
            body.Text = descriptions[step];
            d.Text = $"Tutorial · {step + 1} de {titles.Length}";
            next!.Text = step == titles.Length - 1 ? "Finalizar" : "Siguiente";
            prev!.Enabled = step > 0;
            tabs.SelectedIndex = step == 1 && role != "admin" ? 2 : new[]
            {
                0,
                4,
                1,
                2,
                3,
                3
            }[step];
        }

        next = Button("Siguiente", () =>
        {
            if (step < titles.Length - 1)
            {
                step++;
                Update();
            }
            else
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(TutorialFile)!);
                    File.WriteAllText(TutorialFile, "completed");
                }
                catch (Exception e)
                {
                    MessageBox.Show(d, "No se pudo guardar la preferencia: " + e.Message);
                }

                d.Close();
            }
        });
        prev = Button("Anterior", () =>
        {
            if (step > 0)
            {
                step--;
                Update();
            }
        });
        buttons.Controls.Add(next);
        buttons.Controls.Add(prev);
        buttons.Controls.Add(Button("Cerrar", () => d.Close()));
        d.Controls.Add(body);
        d.Controls.Add(title);
        d.Controls.Add(buttons);
        Update();
        d.ShowDialog(this);
    }

    static string RoleLabel(string r) => r == "admin" ? "Administrador" : "Empleado general";
    static bool NumericCode(string s) => s.Length >= 2 && s.Length <= 12 && s.All(c => c >= '0' && c <= '9');
    static void DigitsOnly(TextBox box)
    {
        box.MaxLength = 12;
        box.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && (e.KeyChar < '0' || e.KeyChar > '9'))
                e.Handled = true;
        };
    }

    void EnableOtp()
    {
        service.CurrentUser();
        using var d = new Form
        {
            Text = "Verificación en dos pasos",
            Width = 620,
            Height = 460,
            StartPosition = FormStartPosition.CenterParent,
            BackColor = Sand
        };
        var f = Flow();
        f.Dock = DockStyle.Fill;
        f.FlowDirection = FlowDirection.TopDown;
        f.WrapContents = false;
        var pass = new TextBox
        {
            Width = 500,
            UseSystemPasswordChar = true,
            MaxLength = 256
        };
        var secret = new TextBox
        {
            Width = 500,
            ReadOnly = true
        };
        var otp = new TextBox
        {
            Width = 200,
            MaxLength = 6
        };
        Field(f, "Contraseña actual", pass);
        f.Controls.Add(Button("Generar clave de configuración", () => Safe(() =>
        {
            secret.Text = service.GenerateOtpSecret(pass.Text);
        })));
        Field(f, "Clave de autenticador", secret);
        f.Controls.Add(new Label { Width = 540, Height = 80, Text = "Agregue esta clave manualmente a su autenticador. Seleccione una cuenta basada en tiempo de seis dígitos. Guarde la clave en un lugar seguro." });
        Field(f, "Código temporal", otp);
        f.Controls.Add(Button("Activar", () => Safe(() =>
        {
            service.EnableOtp(pass.Text, otp.Text.Trim());
            d.Close();
            ClearSession();
            MessageBox.Show(this, "Verificación activada. Vuelva a iniciar sesión con un código nuevo.", "Seguridad");
        })));
        d.Controls.Add(f);
        d.ShowDialog(this);
    }

    string? PasswordReset(string selected)
    {
        using var d = new Form
        {
            Text = "Cambiar contraseña",
            Width = 480,
            Height = 310,
            StartPosition = FormStartPosition.CenterParent
        };
        var f = Flow();
        f.Dock = DockStyle.Fill;
        f.FlowDirection = FlowDirection.TopDown;
        f.WrapContents = false;
        f.Controls.Add(new Label { Text = "Usuario: " + selected, AutoSize = true });
        var p = new TextBox
        {
            Width = 350,
            UseSystemPasswordChar = true,
            MaxLength = 256
        };
        var q = new TextBox
        {
            Width = 350,
            UseSystemPasswordChar = true,
            MaxLength = 256
        };
        Field(f, "Nueva contraseña (mín. 12)", p);
        Field(f, "Confirmar contraseña", q);
        var b = Button("Guardar contraseña", () =>
        {
            if (p.Text.Length < 12 || p.Text != q.Text)
            {
                MessageBox.Show(d, "Las contraseñas deben coincidir y tener al menos 12 caracteres.");
                return;
            }

            d.DialogResult = DialogResult.OK;
            d.Close();
        });
        f.Controls.Add(b);
        d.Controls.Add(f);
        d.AcceptButton = b;
        return d.ShowDialog(this) == DialogResult.OK ? p.Text : null;
    }

    string? Ask(string title)
    {
        using var d = new Form
        {
            Text = title,
            Width = 480,
            Height = 190,
            StartPosition = FormStartPosition.CenterParent
        };
        var f = Flow();
        var t = new TextBox
        {
            Width = 390
        };
        Field(f, title, t);
        var b = Button("Aceptar", () =>
        {
            d.DialogResult = DialogResult.OK;
            d.Close();
        });
        f.Controls.Add(b);
        d.Controls.Add(f);
        d.AcceptButton = b;
        return d.ShowDialog(this) == DialogResult.OK ? t.Text : null;
    }

    static string YesNo(bool value) => value ? "Sí" : "No";
    void BuildSecurityPages()
    {
        var up = Page("Usuarios");
        var uf = Flow();
        var name = new TextBox();
        DigitsOnly(name);
        var display = new TextBox
        {
            Width = 240,
            MaxLength = 120
        };
        var pass = new TextBox
        {
            UseSystemPasswordChar = true
        };
        var roles = Combo("Empleado general", "Administrador");
        var users = Grid();
        SetColumns(users, "Clave", "Nombre completo", "Tipo de usuario", "Protegida", "Baja", "Puede eliminar");
        var searchUsers = new TextBox
        {
            Width = 220
        };
        Field(uf, "Buscar usuario", searchUsers);
        UserView[] cachedUsers = [];
        void FilterUsers()
        {
            users.Rows.Clear();
            foreach (var u in cachedUsers.Where(u => Has(u.Code, searchUsers.Text) || Has(u.DisplayName, searchUsers.Text)))
            {
                var i = users.Rows.Add(u.Code, u.DisplayName, RoleLabel(u.Role), YesNo(u.Protected), YesNo(u.Disabled), YesNo(u.CanDelete));
                users.Rows[i].Tag = u.Id;
            }
        }

        searchUsers.TextChanged += (_, _) => FilterUsers();
        up.Controls.Add(users);
        clearPrivate.Add(() =>
        {
            cachedUsers = [];
            searchUsers.Clear();
            users.Rows.Clear();
            name.Clear();
            display.Clear();
            pass.Clear();
            roles.SelectedIndex = 0;
        });
        void LoadUsers()
        {
            cachedUsers = service.Users();
            FilterUsers();
        }

        Field(uf, "Clave numérica", name);
        Field(uf, "Nombre completo", display);
        Field(uf, "Contraseña (mín. 12)", pass);
        Field(uf, "Tipo de usuario", roles);
        uf.Controls.Add(Button("Crear usuario", () => Safe(() =>
        {
            if (!NumericCode(name.Text))
                throw new Exception("La clave debe tener de 2 a 12 dígitos.");
            service.CreateUser(name.Text.Trim(), display.Text, pass.Text, roles.SelectedIndex == 1 ? "admin" : "employee");
            pass.Clear();
            name.Clear();
            display.Clear();
            LoadUsers();
            MessageBox.Show("Usuario creado correctamente");
        })));
        uf.Controls.Add(Button("Consultar usuarios", () => Safe(LoadUsers)));
        uf.Controls.Add(Button("Asignar clave / nombre", () => Safe(() =>
        {
            if (users.CurrentRow?.Tag is not string old)
                throw new Exception("Seleccione un usuario del catálogo.");
            if (old == "1")
                throw new Exception("La cuenta principal está protegida.");
            if (!NumericCode(name.Text) || display.Text.Trim().Length < 2)
                throw new Exception("Capture la nueva clave numérica y el nombre completo.");
            if (MessageBox.Show("Se conservará la contraseña y el historial. La sesión del usuario se cerrará. ¿Continuar?", "Actualizar usuario", MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            service.RenameUser(old, name.Text, display.Text);
            MessageBox.Show("Clave actualizada. Si modificó su propia cuenta, vuelva a iniciar sesión.");
            name.Clear();
            display.Clear();
            if (old == user)
            {
                ClearSession();
            }
            else
                LoadUsers();
        })));
        uf.Controls.Add(Button("Cambiar contraseña", () => Safe(() =>
        {
            if (users.CurrentRow?.Tag is not string target)
                throw new Exception("Seleccione un usuario del catálogo.");
            if (target == "1" && !recoveryAccount)
                throw new Exception("La cuenta principal está protegida.");
            var selected = users.CurrentRow.Cells[1].Value?.ToString() ?? target;
            var newPassword = PasswordReset(selected);
            if (newPassword == null)
                return;
            service.ResetPassword(target, newPassword);
            MessageBox.Show(this, "Contraseña actualizada. Las sesiones anteriores de esa cuenta se invalidaron.", "Seguridad");
            if (target == user)
            {
                ClearSession();
            }
            else
                LoadUsers();
        })));
        var disable = Button("Dar de baja", () => Safe(() =>
        {
            if (users.CurrentRow?.Tag is not string id)
                return;
            if (MessageBox.Show(this, "¿Dar de baja al usuario seleccionado? Su historial se conserva.", "Confirmación", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            service.DisableUser(id);
            LoadUsers();
        }));
        uf.Controls.Add(disable);
        var grant = Button("Permiso de eliminación", () => Safe(() =>
        {
            if (users.CurrentRow?.Tag is not string id)
                return;
            var answer = MessageBox.Show(this, "Sí: conceder permiso. No: revocar permiso.", "Permiso de eliminación", MessageBoxButtons.YesNoCancel);
            if (answer == DialogResult.Cancel)
                return;
            service.SetDeletePermission(id, answer == DialogResult.Yes);
            LoadUsers();
        }));
        uf.Controls.Add(grant);
        var recover = Button("Configurar recuperación autorizada", () => Safe(() =>
        {
            using var d = new Form
            {
                Text = "Recuperación administrativa",
                Width = 590,
                Height = 260,
                StartPosition = FormStartPosition.CenterParent
            };
            var f = Flow();
            f.Dock = DockStyle.Fill;
            var p = new TextBox
            {
                Width = 400,
                UseSystemPasswordChar = true
            };
            Field(f, "Contraseña actual", p);
            f.Controls.Add(Button("Generar credencial única", () => Safe(() =>
            {
                var secret = service.CreateRecovery(p.Text);
                p.Clear();
                using var show = new Form
                {
                    Text = "Guardar credencial de recuperación",
                    Width = 600,
                    Height = 220,
                    StartPosition = FormStartPosition.CenterParent
                };
                var x = Flow();
                x.Dock = DockStyle.Fill;
                Field(x, "Credencial única para recuperación (custodia de TI)", new TextBox { Width = 520, ReadOnly = true, Text = secret });
                show.Controls.Add(x);
                show.ShowDialog(d);
                d.Close();
                LoadUsers();
            })));
            d.Controls.Add(f);
            d.ShowDialog(this);
        }));
        uf.Controls.Add(recover);
        tabs.SelectedIndexChanged += (_, _) =>
        {
            disable.Visible = canDelete;
            grant.Visible = rootAccount || recoveryAccount;
            recover.Visible = rootAccount;
            if (SignedIn && tabs.SelectedTab == up)
                Safe(LoadUsers);
        };
        up.Controls.Add(uf);
        var ap = Page("Autorizaciones");
        var ag = Grid();
        SetColumns(ag, "Solicitud", "Folio", "Solicitante", "Motivo", "Estado del vehículo", "Cajón", "Fecha solicitud");
        ap.Controls.Add(ag);
        var af = Flow();
        clearPrivate.Add(() => ag.Rows.Clear());
        void LoadRequests()
        {
            ag.Rows.Clear();
            foreach (var request in service.PendingApprovals())
                ag.Rows.Add(request.Id, request.Folio, request.Requester, request.Reason, request.State, request.Spot, request.Created);
        }

        af.Controls.Add(Button("Consultar solicitudes", () => Safe(LoadRequests)));
        af.Controls.Add(Button("Autorizar cancelación", () => Safe(() =>
        {
            if (ag.CurrentRow == null)
                return;
            var id = ag.CurrentRow.Cells[0].Value?.ToString();
            var folio = ag.CurrentRow.Cells[1].Value?.ToString();
            if (MessageBox.Show(this, "¿Cancelar el registro " + folio + "? Si sigue ocupado, verifique físicamente que el vehículo ya no esté en el cajón. Se conservará el historial.", "Confirmar cancelación", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            if (id == null)
                return;
            service.ApproveCancellation(id);
            LoadParking();
            LoadRequests();
            MessageBox.Show(this, "Registro " + folio + " cancelado correctamente.", "Cancelación registrada");
        })));
        ap.Controls.Add(af);
        var au = Page("Auditoría");
        var audit = Grid();
        SetColumns(audit, "Folio", "Fecha cancelación", "Administrador", "Solicitante", "Motivo");
        au.Controls.Add(audit);
        clearPrivate.Add(() => audit.Rows.Clear());
        var aup = Flow();
        aup.Controls.Add(Button("Consultar cancelaciones", () => Safe(() =>
        {
            audit.Rows.Clear();
            foreach (var v in service.CancellationHistory())
                audit.Rows.Add(v.folio, v.cancelled, v.cancelBy, v.cancelRequester, v.cancelReason);
        })));
        aup.Controls.Add(Button("Auditoría de usuarios", () => Safe(() =>
        {
            audit.Rows.Clear();
            foreach (var v in service.AccountHistory())
                audit.Rows.Add("Usuario", v.At, v.Actor, v.Target, v.Action);
        })));
        au.Controls.Add(aup);
        foreach (var b in adminButtons)
            b.Visible = false;
    }

    static bool IsActive(Visit v) => v.IsActive;
    static string VisitState(Visit v) => v.Status;
    static DateTime? Date(string? x) => DateTimeOffset.TryParse(x, out var d) ? d.LocalDateTime : null;
    static bool Range(string? x, DateTimePicker a, DateTimePicker b)
    {
        var d = Date(x);
        return (!a.Checked && !b.Checked) || (d.HasValue && (!a.Checked || d.Value.Date >= a.Value.Date) && (!b.Checked || d.Value.Date <= b.Value.Date));
    }

    static bool Has(string? a, string b) => (a ?? "").Contains(b.Trim(), StringComparison.CurrentCultureIgnoreCase);
    IEnumerable<Visit> Matching(Snapshot? source = null)
    {
        var snapshot = source ?? data;
        var q = snapshot.visits.Where(v =>
        {
            var values = new Dictionary<string, string?>
            {
                {
                    "folio",
                    v.folio
                },
                {
                    "plates",
                    v.plates
                },
                {
                    "guest",
                    v.guest
                },
                {
                    "suite",
                    v.suite
                },
                {
                    "spot",
                    v.spot
                },
                {
                    "model",
                    v.model
                },
                {
                    "color",
                    v.color
                },
                {
                    "employee",
                    v.employee
                },
                {
                    "releasedBy",
                    v.releasedBy
                }
            };
            return (state.Text == "Todos" || (state.Text == "Ocupados" ? IsActive(v) : state.Text == "Cancelados" ? !string.IsNullOrEmpty(v.cancelled) : VisitState(v) == "Retirado")) && (section.Text == "Todas" || string.IsNullOrEmpty(section.Text) || snapshot.spots.Any(s => s.id == v.spot && s.section == section.Text)) && values.All(x => Has(x.Value, filters[x.Key].Text)) && Has(string.Join(" ", values.Values.Append(v.damage).Append(v.notes)), filters["all"].Text) && Range(v.@in, inFrom, inTo) && Range(v.@out, outFrom, outTo);
        });
        return order.Text switch
        {
            "Entrada antigua" => q.OrderBy(v => Date(v.@in)),
            "Salida reciente" => q.OrderByDescending(v => Date(v.@out)),
            "Folio" => q.OrderBy(v => v.folio),
            _ => q.OrderByDescending(v => Date(v.@in))};
    }

    void RenderHistory()
    {
        if (filters.Count < 10 || grid.Columns.Count == 0)
            return;
        var id = grid.CurrentRow?.Tag as Visit;
        grid.Rows.Clear();
        var matches = Matching().ToArray();
        historyPage = Math.Min(historyPage, Math.Max(0, (matches.Length - 1) / 100));
        foreach (var v in matches.Skip(historyPage * 100).Take(100))
        {
            var i = grid.Rows.Add(v.spot, v.folio, v.model, v.plates, v.suite, v.guest, Date(v.@in)?.ToString("g"), Date(v.@out)?.ToString("g"), VisitState(v));
            grid.Rows[i].Tag = v;
            if (VisitState(v) == "Cancelado")
            {
                grid.Rows[i].DefaultCellStyle.BackColor = Color.MistyRose;
                grid.Rows[i].DefaultCellStyle.ForeColor = Color.Maroon;
            }

            if (v.id == id?.id)
            {
                grid.CurrentCell = grid.Rows[i].Cells[0];
                grid.Rows[i].Selected = true;
            }
        }

        count.Text = $"Página {historyPage + 1} · {matches.Length} coincidencias";
    }

    void Details()
    {
        if (grid.CurrentRow?.Tag is Visit v)
            ShowVisit(v);
    }

    void ShowVisit(Visit v)
    {
        using var d = new Form
        {
            Text = "Detalle del vehículo",
            Width = 600,
            Height = 550,
            StartPosition = FormStartPosition.CenterParent
        };
        var p = Flow();
        p.Dock = DockStyle.Fill;
        p.FlowDirection = FlowDirection.TopDown;
        p.WrapContents = false;
        p.AutoScroll = true;
        d.Controls.Add(p);
        foreach (var x in new[]
        {
            ("Cajón", v.spot),
            ("Folio", v.folio),
            ("Modelo", v.model),
            ("Placas", v.plates),
            ("Color", v.color),
            ("Suite", v.suite),
            ("Huésped", v.guest),
            ("Daños", v.damage),
            ("Observaciones", v.notes),
            ("Empleado entrada", v.employee),
            ("Entrada", v.@in),
            ("Salida", v.@out),
            ("Empleado salida", v.releasedBy)
        }

        )
            p.Controls.Add(new Label { Text = x.Item1 + ": " + x.Item2, AutoSize = true, MaximumSize = new Size(550, 0) });
        if (IsActive(v))
        {
            p.Controls.Add(Button("Confirmar salida", () =>
            {
                if (MessageBox.Show(d, "Verifique el ticket y la autorización antes de entregar. ¿Confirmar?", "Salida", MessageBoxButtons.YesNo) != DialogResult.Yes)
                    return;
                Safe(() =>
                {
                    service.RegisterExit(v.id);
                    d.Close();
                    LoadParking();
                });
            }));
        }

        if (!string.IsNullOrEmpty(v.cancelled))
        {
            foreach (var x in new[]
            {
                ("Estado", "Cancelado"),
                ("Fecha cancelación", v.cancelled),
                ("Administrador", v.cancelBy),
                ("Solicitante", v.cancelRequester),
                ("Motivo", v.cancelReason)
            }

            )
                p.Controls.Add(new Label { Text = x.Item1 + ": " + x.Item2, AutoSize = true, MaximumSize = new Size(550, 0) });
        }
        else
            p.Controls.Add(Button(role == "admin" ? "Cancelar registro" : "Solicitar cancelación", () => Safe(() =>
            {
                var reason = Ask("Motivo de cancelación");
                if (reason == null)
                    return;
                if (role == "admin")
                {
                    if (MessageBox.Show(d, "¿Cancelar el folio " + v.folio + "? Verifique que el vehículo no ocupe físicamente el cajón si sigue activo. El historial se conservará.", "Confirmar cancelación", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return;
                    service.CancelVisit(v.id, reason);
                    MessageBox.Show(d, "Registro cancelado correctamente.");
                }
                else
                {
                    service.RequestCancellation(v.id, reason);
                    MessageBox.Show(d, "Solicitud enviada al administrador. No se requiere código. Puede registrar la salida normalmente si el vehículo se retira.");
                }

                d.Close();
                LoadParking();
            })));
        d.ShowDialog(this);
    }

    bool exporting;
    async Task Export()
    {
        if (exporting)
            return;
        var snapshot = service.ReadParkingForExport();
        exporting = true;
        int g = generation;
        var ct = sessionCancel.Token;
        string? tmp = null;
        try
        {
            using var dlg = new SaveFileDialog
            {
                Filter = "CSV (*.csv)|*.csv",
                FileName = "valet-historial.csv",
                DefaultExt = "csv",
                AddExtension = true,
                RestoreDirectory = true,
                OverwritePrompt = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog(this) != DialogResult.OK || !Current(g))
                return;
            // Capture current filter values on UI thread; write the snapshot outside it.
            var rows = Matching(snapshot).ToArray();
            var destination = dlg.FileName;
            tmp = Path.Combine(Path.GetDirectoryName(destination)!, ".valet-" + Guid.NewGuid().ToString("N") + ".tmp");
            var staging = tmp;
            status.Text = "Exportando " + rows.Length + " registros...";
            await Task.Run(() =>
            {
                static string Cell(string? x)
                {
                    var v = x ?? "";
                    var t = v.TrimStart();
                    if (t.Length > 0 && "=+-@".Contains(t[0]))
                        v = "'" + v;
                    return "\"" + v.Replace("\"", "\"\"") + "\"";
                }

                using var w = new StreamWriter(staging, false, new UTF8Encoding(true));
                w.WriteLine("Cajón,Folio,Modelo,Placas,Color,Suite,Huésped,Daños,Observaciones,Empleado entrada,Entrada,Salida,Empleado salida,Estado,Fecha cancelación,Administrador,Solicitante,Motivo cancelación");
                foreach (var v in rows)
                {
                    ct.ThrowIfCancellationRequested();
                    w.WriteLine(string.Join(",", new[] { v.spot, v.folio, v.model, v.plates, v.color, v.suite, v.guest, v.damage, v.notes, v.employee, v.@in, v.@out, v.releasedBy, VisitState(v), v.cancelled, v.cancelBy, v.cancelRequester, v.cancelReason }.Select(Cell)));
                }
            }, ct);
            if (!Current(g) || ct.IsCancellationRequested)
                return;
            File.Move(staging, destination, true);
            tmp = null;
            MessageBox.Show(this, "Se exportaron " + rows.Length + " registros correctamente.", "Exportación CSV", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        finally
        {
            if (tmp != null)
            {
                try
                {
                    File.Delete(tmp);
                }
                catch
                {
                }
            }

            exporting = false;
            if (Current(g))
                status.Text = "Modo local · sesión activa";
        }
    }
}
