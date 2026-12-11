using System.Globalization;
using System.Text.Json;

namespace HabitShare.Core.Localization;

/// <summary>
/// Small, dependency-free localisation layer. English is the default; Spanish
/// is opt-in and persisted in the user's local HabitShare folder. UI markup and
/// generated strings both read from here, and switching language also switches
/// the current culture so dates and month names follow suit.
/// </summary>
public sealed class Localizer
{
    public const string English = "en";
    public const string Spanish = "es";

    private static readonly Lazy<Localizer> LazyInstance = new(() => new Localizer());

    private readonly string _settingsPath;
    private string _language = English;

    private Localizer()
    {
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HabitShare");
        _settingsPath = Path.Combine(dataDirectory, "settings.json");

        _language = ReadSavedLanguage() ?? English;
        ApplyCulture();
    }

    public static Localizer Instance => LazyInstance.Value;

    /// <summary>Raised after the language changed so the shell can rebuild its views.</summary>
    public event Action? LanguageChanged;

    public string Language => _language;

    public bool IsSpanish => _language == Spanish;

    public CultureInfo Culture => IsSpanish
        ? CultureInfo.GetCultureInfo("es-ES")
        : CultureInfo.GetCultureInfo("en-US");

    public IReadOnlyList<LanguageChoice> Languages { get; } =
    [
        new(English, "English"),
        new(Spanish, "Español")
    ];

    /// <summary>Switches the language, persists the choice and refreshes the culture.</summary>
    public void SetLanguage(string code)
    {
        var normalized = string.Equals(code, Spanish, StringComparison.OrdinalIgnoreCase)
            ? Spanish
            : English;

        if (normalized == _language)
        {
            return;
        }

        _language = normalized;
        SaveLanguage();
        ApplyCulture();
        LanguageChanged?.Invoke();
    }

    /// <summary>Changes the language for this process only (used by the console demo).</summary>
    public void UseLanguageWithoutSaving(string code)
    {
        _language = string.Equals(code, Spanish, StringComparison.OrdinalIgnoreCase)
            ? Spanish
            : English;
        ApplyCulture();
        LanguageChanged?.Invoke();
    }

    public string T(string key)
        => Strings.TryGetValue(key, out var entry)
            ? (IsSpanish ? entry.Es : entry.En)
            : key;

    public string T(string key, params object?[] arguments)
        => string.Format(Culture, T(key), arguments);

    // Culture-aware date patterns shared by the views and the console demo.
    public string LongDatePattern => IsSpanish ? "dddd, d 'de' MMMM" : "dddd, MMMM d";

    public string LongShortDatePattern => IsSpanish ? "dddd, d MMM" : "dddd, MMM d";

    public string MonthDayPattern => IsSpanish ? "d MMM" : "MMM d";

    public string WeekdayDate(DateOnly date)
        => date.ToString(IsSpanish ? "ddd, d MMM" : "ddd, MMM d", Culture);

    public string MonthLabel(DateOnly monthStart)
    {
        var label = monthStart.ToString("MMM yyyy", Culture);
        return label.Length == 0 ? label : char.ToUpper(label[0], Culture) + label[1..];
    }

    private void ApplyCulture()
    {
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    private string? ReadSavedLanguage()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                return null;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(_settingsPath));
            if (document.RootElement.TryGetProperty("language", out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                return string.Equals(value.GetString(), Spanish, StringComparison.OrdinalIgnoreCase)
                    ? Spanish
                    : English;
            }
        }
        catch
        {
            // A broken or missing settings file simply means the default language.
        }

        return null;
    }

    private void SaveLanguage()
    {
        try
        {
            var directory = Path.GetDirectoryName(_settingsPath)!;
            Directory.CreateDirectory(directory);
            File.WriteAllText(_settingsPath, $"{{\"language\":\"{_language}\"}}");
        }
        catch
        {
            // The in-memory choice still applies for this session.
        }
    }

    public readonly record struct LanguageChoice(string Code, string Name);

    private static readonly Dictionary<string, (string En, string Es)> Strings = new()
    {
        // Shell and navigation.
        ["AppName"] = ("HabitShare", "HabitShare"),
        ["TaglineDesktop"] = ("Build habits together.", "Crea hábitos juntos."),
        ["TaglineMobile"] = ("Build habits. Keep each other in the loop.", "Crea hábitos. Manteneos al día."),
        ["Today"] = ("Today", "Hoy"),
        ["NavTodaySubtitle"] = ("Check in and keep the streak", "Registra y mantén la racha"),
        ["Friends"] = ("Friends", "Amigos"),
        ["NavFriendsSubtitle"] = ("Local identity, sync and shared habits", "Identidad local, sincronización y hábitos compartidos"),
        ["ProgressCard"] = ("Progress card", "Progreso"),
        ["NewHabit"] = ("+ New habit", "+ Nuevo hábito"),
        ["LocalIdentity"] = ("Local identity", "Identidad local"),
        ["InvitationsBackups"] = ("Invitations and backups", "Invitaciones y copias"),
        ["Shortcuts"] = ("Ctrl+N new habit  ·  Esc close", "Ctrl+N nuevo hábito  ·  Esc cerrar"),
        ["Language"] = ("Language", "Idioma"),

        // Stats.
        ["StatDue"] = ("due", "pendientes"),
        ["StatDone"] = ("done", "hechos"),
        ["StatBestStreak"] = ("best streak", "mejor racha"),
        ["StatCheckIns"] = ("check-ins", "registros"),
        ["StatDueToday"] = ("due today", "pendientes hoy"),
        ["StatDoneToday"] = ("done today", "hechos hoy"),
        ["StatBest"] = ("best", "mejor"),
        ["StatStreak"] = ("streak", "racha"),
        ["Stat30Days"] = ("30 days", "30 días"),
        ["Stat30DayConsistency"] = ("30-day consistency", "constancia de 30 días"),

        // Habit list.
        ["YourHabits"] = ("Your habits", "Tus hábitos"),
        ["NoHabitsMobile"] = ("No habits yet. Tap + New habit to start your journey.", "Aún no hay hábitos. Toca + Nuevo hábito para empezar."),
        ["NoHabits"] = ("No habits yet.", "Aún no hay hábitos."),
        ["NoHabitsHint"] = ("Create your first habit with + New habit. Each habit can be shared with friends or kept private.", "Crea tu primer hábito con + Nuevo hábito. Cada hábito se puede compartir con amigos o mantener privado."),
        ["ArchivedHabits"] = ("Archived habits", "Hábitos archivados"),
        ["NothingArchived"] = ("Nothing archived.", "No hay nada archivado."),
        ["ArchivedHint"] = ("Restore a habit to bring it back, or delete it for good.", "Restaura un hábito para recuperarlo o elimínalo definitivamente."),
        ["Restore"] = ("Restore", "Restaurar"),
        ["Delete"] = ("Delete", "Eliminar"),
        ["DeleteHabitTitle"] = ("Delete this habit?", "¿Eliminar este hábito?"),
        ["DeleteHabitBody"] = ("This removes the habit and its whole history, including notes. This cannot be undone.", "Esto elimina el hábito y todo su historial, incluidas las notas. No se puede deshacer."),
        ["Cancel"] = ("Cancel", "Cancelar"),
        ["Edit"] = ("Edit", "Editar"),
        ["Details"] = ("Details", "Detalles"),
        ["Close"] = ("Close", "Cerrar"),
        ["Archive"] = ("Archive", "Archivar"),
        ["History"] = ("History", "Historial"),
        ["Last12Months"] = ("Last 12 months", "Últimos 12 meses"),
        ["MonthlySuccess"] = ("Monthly success", "Éxito mensual"),
        ["NoMonthlyData"] = ("No monthly data yet.", "Aún no hay datos mensuales."),
        ["HistoryTap"] = ("Last 8 weeks · tap a day", "Últimas 8 semanas · toca un día"),
        ["HistoryClick"] = ("Last 8 weeks · click a day", "Últimas 8 semanas · haz clic en un día"),
        ["RestDay"] = ("rest day", "día de descanso"),
        ["Missed"] = ("missed", "fallado"),
        ["StoredLocally"] = ("Stored locally", "Guardado localmente"),

        // Detail sheet.
        ["NotePlaceholder"] = ("Add a note for this day...", "Añade una nota para este día..."),
        ["SaveNote"] = ("Save note", "Guardar nota"),
        ["ShareWithFriendsTitle"] = ("Share with accepted friends", "Compartir con amigos aceptados"),
        ["ShareWithFriends"] = ("Share with friends", "Compartir con amigos"),
        ["ShareToggleHint"] = ("You keep this habit either way. Turn this off to keep it private and remove it from friends on the next sync.", "El hábito sigue siendo tuyo en cualquier caso. Desactívalo para mantenerlo privado y quitarlo de tus amigos en la próxima sincronización."),
        ["FriendHabitsHint"] = ("Shared with you through signed, encrypted peer updates.", "Compartido contigo mediante actualizaciones firmadas y cifradas entre pares."),

        // Habit form.
        ["SaveHabit"] = ("Save habit", "Guardar hábito"),
        ["HabitName"] = ("Habit name", "Nombre del hábito"),
        ["HabitNamePlaceholder"] = ("e.g. Read 10 pages", "p. ej. Leer 10 páginas"),
        ["WhyItMatters"] = ("Why it matters", "Por qué importa"),
        ["WhyPlaceholderMobile"] = ("e.g. I want to keep learning", "p. ej. Quiero seguir aprendiendo"),
        ["WhyPlaceholderDesktop"] = ("e.g. Keep learning", "p. ej. Seguir aprendiendo"),
        ["Repeat"] = ("Repeat", "Repetir"),
        ["Reminders"] = ("Reminders (up to 3, fires on Android)", "Recordatorios (hasta 3, se activan en Android)"),
        ["EveryDay"] = ("Every day", "Todos los días"),
        ["Weekdays"] = ("Weekdays", "Entre semana"),
        ["Weekends"] = ("Weekends", "Fines de semana"),

        // Share card.
        ["ShareProgressTitle"] = ("Share your progress", "Comparte tu progreso"),
        ["ShareProgressHint"] = ("Choose the habits to include, then copy your card.", "Elige los hábitos que quieres incluir y copia tu tarjeta."),
        ["CopyCard"] = ("Copy card", "Copiar tarjeta"),
        ["FriendsHabits"] = ("Friends' habits", "Hábitos de amigos"),
        ["PrivacyNoteDesktop"] = ("Identity, habits, and contacts stay on this device. Share one signed invitation link or QR code; accepted friends exchange end-to-end encrypted habit snapshots through public relays.", "La identidad, los hábitos y los contactos permanecen en este dispositivo. Comparte un enlace de invitación firmado o un código QR; los amigos aceptados intercambian copias de hábitos cifradas de extremo a extremo a través de relays públicos."),
        ["LocalIdentityAndFriends"] = ("Local identity and friends", "Identidad local y amigos"),

        // Identity setup.
        ["ChooseDisplayName"] = ("Choose a display name", "Elige un nombre visible"),
        ["HowFriendsSeeYou"] = ("How friends should see you", "Cómo te verán tus amigos"),
        ["DisplayName"] = ("Display name", "Nombre visible"),
        ["CreateLocalIdentityTitle"] = ("Create your local identity", "Crea tu identidad local"),
        ["IdentityIntro"] = ("HabitShare has no central account server. Your Ed25519 identity, habits, and friends live on this device. Sharing sends signed, encrypted updates directly between peers; the PC app is a client/backup peer, never an account server.", "HabitShare no tiene servidor de cuentas central. Tu identidad Ed25519, tus hábitos y tus amigos viven en este dispositivo. Compartir envía actualizaciones firmadas y cifradas directamente entre pares; la app de PC es un cliente/copia de seguridad, nunca un servidor de cuentas."),
        ["IdentityTerms"] = ("By creating an identity you accept that no central server hosts your account, that you are responsible for your device and backups, and that public relays used for sync are independent third parties.", "Al crear una identidad aceptas que ningún servidor central aloja tu cuenta, que eres responsable de tu dispositivo y tus copias, y que los relays públicos usados para sincronizar son terceros independientes."),
        ["CreateIdentityButton"] = ("Create my local identity", "Crear mi identidad local"),
        ["ShowSeed"] = ("Show seed phrase", "Mostrar frase semilla"),
        ["CopySeed"] = ("Copy seed phrase", "Copiar frase semilla"),
        ["WrittenDown"] = ("I've written it down", "La he anotado"),
        ["SeedWarning"] = ("Write these 12 words down now. Anyone who has them can control this identity. HabitShare cannot recover a lost phrase.", "Anota estas 12 palabras ahora. Cualquiera que las tenga puede controlar esta identidad. HabitShare no puede recuperar una frase perdida."),
        ["AlreadyHavePhrase"] = ("Already have a recovery phrase?", "¿Ya tienes una frase de recuperación?"),
        ["PhrasePlaceholder"] = ("Enter your 12- or 24-word BIP-39 phrase", "Introduce tu frase BIP-39 de 12 o 24 palabras"),
        ["RestoreIdentityFromPhrase"] = ("Restore identity from phrase", "Restaurar identidad desde la frase"),
        ["IdentityLocalOnly"] = ("Your identity and habits are stored on this device. Share signed invitation links directly; no account or directory is used.", "Tu identidad y tus hábitos se guardan en este dispositivo. Comparte enlaces de invitación firmados directamente; no se usa ninguna cuenta ni directorio."),
        ["LocalContacts"] = ("Local contacts", "Contactos locales"),
        ["InviteIntro"] = ("One invitation link shares your profile and habits. Relays store only opaque encrypted events; they are independent third parties. The PC app is a client/backup peer, never an account server.", "Un enlace de invitación comparte tu perfil y tus hábitos. Los relays solo almacenan eventos cifrados opacos; son terceros independientes. La app de PC es un cliente/copia de seguridad, nunca un servidor de cuentas."),
        ["CreateInvitation"] = ("Create signed invitation", "Crear invitación firmada"),
        ["InviteLinkLabel"] = ("Your habitshare:// invite link", "Tu enlace de invitación habitshare://"),
        ["CopyInvitation"] = ("Copy invitation", "Copiar invitación"),
        ["InviteQrHint"] = ("Your friend can scan this QR code or paste the link. The same link carries your identity, signature, and habit-sharing choice.", "Tu amigo puede escanear este código QR o pegar el enlace. El mismo enlace contiene tu identidad, tu firma y tu elección de compartir hábitos."),
        ["ScanQr"] = ("Scan QR code", "Escanear código QR"),
        ["AcceptInvitationTitle"] = ("Accept a friend's signed invitation", "Acepta la invitación firmada de un amigo"),
        ["InvitePastePlaceholder"] = ("Paste a habitshare://invite link (or a link scanned from a QR code)", "Pega un enlace habitshare://invite (o un enlace escaneado de un código QR)"),
        ["VerifyInvitation"] = ("Verify invitation and create signed acceptance", "Verificar invitación y crear aceptación firmada"),
        ["AcceptanceLinkLabel"] = ("Signed acceptance link", "Enlace de aceptación firmado"),
        ["CopyAcceptance"] = ("Copy acceptance", "Copiar aceptación"),
        ["VerifyAcceptance"] = ("Verify acceptance and add friend", "Verificar aceptación y añadir amigo"),
        ["AcceptancePlaceholder"] = ("Paste the signed acceptance you received", "Pega la aceptación firmada que hayas recibido"),
        ["SharedFriendHabits"] = ("Shared friend habits", "Hábitos compartidos por amigos"),
        ["NoFriendHabits"] = ("No friend habits received yet. Accept a friend, then tap Sync friend habits now.", "Aún no se han recibido hábitos de amigos. Acepta a un amigo y toca Sincronizar hábitos de amigos ahora."),
        ["SyncNow"] = ("Sync friend habits now", "Sincronizar hábitos de amigos ahora"),
        ["FriendHabitsPrivacy"] = ("Habits shared by accepted friends arrive as signed, end-to-end encrypted snapshots. This device stores its own copy; no central HabitShare server is involved.", "Los hábitos compartidos por amigos aceptados llegan como copias firmadas y cifradas de extremo a extremo. Este dispositivo guarda su propia copia; no interviene ningún servidor central de HabitShare."),
        ["EncryptedIdentityBackup"] = ("Encrypted identity backup", "Copia de seguridad cifrada de la identidad"),
        ["BackupPasswordHint"] = ("Use a strong password with at least 12 characters. Anyone with both the backup and password can use this identity.", "Usa una contraseña segura de al menos 12 caracteres. Cualquiera con la copia y la contraseña puede usar esta identidad."),
        ["BackupPassword"] = ("Backup password", "Contraseña de la copia"),
        ["CreateBackup"] = ("Create encrypted backup", "Crear copia cifrada"),
        ["CopyBackup"] = ("Copy encrypted backup", "Copiar copia de seguridad"),
        ["RestoreBackup"] = ("Restore encrypted backup", "Restaurar copia cifrada"),
        ["BackupPlaceholder"] = ("Paste an encrypted identity backup", "Pega una copia de seguridad cifrada de la identidad"),
        ["RestoreFromPhraseTitle"] = ("Restore from recovery phrase", "Restaurar desde frase de recuperación"),
        ["RestorePhraseHint"] = ("Restore using a 12- or 24-word BIP-39 phrase", "Restaura con una frase BIP-39 de 12 o 24 palabras"),
        ["RecoveryPhraseWarning"] = ("Write down this recovery phrase now. Anyone who has it can control this identity. It will not be shown again after confirmation.", "Anota ahora esta frase de recuperación. Cualquiera que la tenga puede controlar esta identidad. No se volverá a mostrar tras la confirmación."),
        ["CopyRecoveryPhrase"] = ("Copy recovery phrase", "Copiar frase de recuperación"),
        ["Ed25519Label"] = ("Ed25519 public key (signs invitations and check-ins)", "Clave pública Ed25519 (firma invitaciones y registros)"),
        ["UserIdLabel"] = ("User ID (SHA-256 of the Ed25519 public key)", "ID de usuario (SHA-256 de la clave pública Ed25519)"),
        ["NostrKeyLabel"] = ("Derived Nostr key (encrypted relay transport only)", "Clave Nostr derivada (solo transporte cifrado por relay)"),
        ["EncryptedBackup"] = ("Encrypted backup", "Copia cifrada"),
        ["SaveDisplayName"] = ("Save display name", "Guardar nombre visible"),

        // QR scanner.
        ["QrIntro"] = ("Choose a photo or screenshot of a HabitShare QR code. The signed link is verified before any friend or habit is added.", "Elige una foto o captura de pantalla de un código QR de HabitShare. El enlace firmado se verifica antes de añadir cualquier amigo o hábito."),
        ["ChooseQrImage"] = ("Choose QR image", "Elegir imagen QR"),
        ["OrPasteLink"] = ("Or paste the link", "O pega el enlace"),
        ["UseLink"] = ("Use link", "Usar enlace"),

        // Generated habit strings.
        ["ReminderOne"] = ("1 reminder", "1 recordatorio"),
        ["RemindersCount"] = ("{0} reminders", "{0} recordatorios"),
        ["ReminderSingular"] = ("Reminder", "Recordatorio"),
        ["ReminderPlural"] = ("Reminders", "Recordatorios"),
        ["ReminderChannelName"] = ("Habit reminders", "Recordatorios de hábitos"),
        ["ReminderChannelDescription"] = ("Daily nudges for the habits you want to keep.", "Avisos diarios para los hábitos que quieres mantener."),
        ["ReminderNotificationText"] = ("A small step today keeps the streak alive.", "Un pequeño paso hoy mantiene viva la racha."),
        ["ReminderNotificationTitle"] = ("Time for {0}", "Es hora de {0}"),
        ["NoReminder"] = ("No reminder", "Sin recordatorio"),
        ["MetaWithReminder"] = ("{0} · {1} · best {2} · {3} check-ins", "{0} · {1} · mejor {2} · {3} registros"),
        ["Meta"] = ("{0} · best {1} · {2} check-ins", "{0} · mejor {1} · {2} registros"),
        ["WeekProgress"] = ("{0}/{1} this week", "{0}/{1} esta semana"),
        ["SharedWithFriends"] = ("Shared with accepted friends", "Compartido con amigos aceptados"),
        ["PrivateOnDevice"] = ("Private - kept only on this device", "Privado: solo en este dispositivo"),
        ["MakePrivate"] = ("Make private", "Hacer privado"),
        ["StreakOneDay"] = ("1 day", "1 día"),
        ["StreakDays"] = ("{0} days", "{0} días"),
        ["CheckInDoneToday"] = ("✓ Done today", "✓ Hecho hoy"),
        ["CheckInAction"] = ("Check in", "Registrar"),
        ["RestDayLabel"] = ("Rest day", "Día de descanso"),
        ["StatusDoneToday"] = ("Done today", "Hecho hoy"),
        ["StatusDueToday"] = ("Due today", "Pendiente hoy"),
        ["ArchivedButton"] = ("Archived ({0})", "Archivados ({0})"),

        // Day sheet and heatmap.
        ["NewHabitTitle"] = ("New habit", "Nuevo hábito"),
        ["NewHabitPrompt"] = ("What do you want to show up for?", "¿Para qué quieres estar presente?"),
        ["EditHabitTitle"] = ("Edit habit", "Editar hábito"),
        ["EditHabitPrompt"] = ("Adjust the plan, not the ambition.", "Ajusta el plan, no la ambición."),
        ["MarkDone"] = ("Mark done", "Marcar como hecho"),
        ["UndoDay"] = ("Undo this day", "Deshacer este día"),
        ["BeforeStart"] = ("Before the habit started", "Antes de empezar el hábito"),
        ["ScheduledDone"] = ("Scheduled day · done", "Día programado · hecho"),
        ["RestLogged"] = ("Rest day · logged", "Día de descanso · registrado"),
        ["ScheduledNotDone"] = ("Scheduled day · not done", "Día programado · sin hacer"),
        ["RestNotScheduled"] = ("Rest day · not scheduled", "Día de descanso · no programado"),
        ["TodayDot"] = ("Today · {0}", "Hoy · {0}"),
        ["NothingScheduledWeek"] = ("Nothing scheduled this week yet.", "Nada programado esta semana todavía."),
        ["WeekCheckIns"] = ("{0} of {1} check-ins this week", "{0} de {1} registros esta semana"),
        ["StateFuture"] = ("future", "futuro"),
        ["StateBeforeStart"] = ("before start", "antes del inicio"),
        ["StateDone"] = ("done", "hecho"),
        ["StateMissed"] = ("missed", "fallado"),
        ["StateRest"] = ("rest day", "día de descanso"),

        // Form and status messages.
        ["PickDay"] = ("Pick at least one day", "Elige al menos un día"),
        ["ReminderUnique"] = ("Choose a different time for each reminder.", "Elige una hora distinta para cada recordatorio."),
        ["StatusHabitName"] = ("Give your habit a name.", "Ponle un nombre a tu hábito."),
        ["StatusPickDay"] = ("Pick at least one day to repeat.", "Elige al menos un día para repetir."),
        ["StatusAdded"] = ("Added \"{0}\". Small steps count!", "«{0}» añadido. ¡Los pequeños pasos cuentan!"),
        ["StatusUpdated"] = ("Habit updated.", "Hábito actualizado."),
        ["StatusBeforeStart"] = ("This day is before the habit started.", "Este día es anterior al inicio del hábito."),
        ["StatusFuture"] = ("Future days can't be checked in yet.", "Todavía no se puede registrar un día futuro."),
        ["StatusNotScheduledToday"] = ("{0} isn't scheduled today, so it can't be marked done.", "{0} no está programado hoy, así que no se puede marcar como hecho."),
        ["StatusNotScheduledDay"] = ("This day isn't scheduled for this habit, so it can't be marked done.", "Este día no está programado para este hábito, así que no se puede marcar como hecho."),
        ["StatusCheckInSaved"] = ("Check-in saved.", "Registro guardado."),
        ["StatusCheckInRemoved"] = ("Removed that check-in.", "Registro eliminado."),
        ["StatusNoteSaved"] = ("Note saved.", "Nota guardada."),
        ["StatusNotesPast"] = ("Notes are for days that already happened.", "Las notas son para días que ya han pasado."),
        ["StatusNoteCleared"] = ("Note cleared.", "Nota borrada."),
        ["StatusNiceWork"] = ("Nice work! {0} is at a {1}-day streak.", "¡Bien hecho! {0} lleva una racha de {1} días."),
        ["StatusRemovedToday"] = ("Removed today's check-in for {0}.", "Se ha eliminado el registro de hoy de {0}."),
        ["StatusSharedAgain"] = ("Shared with friends again.", "Se ha vuelto a compartir con amigos."),
        ["StatusPrivateNow"] = ("Private now. Friends will stop seeing it on the next sync.", "Ahora es privado. Tus amigos dejarán de verlo en la próxima sincronización."),
        ["StatusSharedHabit"] = ("{0} is shared with accepted friends again.", "{0} se comparte de nuevo con amigos aceptados."),
        ["StatusPrivateHabit"] = ("{0} is private and stays only on this device.", "{0} es privado y solo permanece en este dispositivo."),
        ["StatusArchived"] = ("Archived {0}. You can restore it any time.", "Has archivado {0}. Puedes restaurarlo cuando quieras."),
        ["StatusRestored"] = ("{0} is back in your list.", "{0} vuelve a tu lista."),
        ["StatusDeleted"] = ("Deleted \"{0}\".", "Has eliminado «{0}»."),
        ["StatusCopied"] = ("Copied! Paste it wherever you like.", "¡Copiado! Pégalo donde quieras."),

        // Monthly success.
        ["MonthlyNoDays"] = ("No scheduled days this month", "Sin días programados este mes"),
        ["MonthlyDoneOfScheduledSoFar"] = ("{0} of {1} scheduled days so far", "{0} de {1} días programados hasta ahora"),
        ["MonthlyDoneOfScheduled"] = ("{0} of {1} scheduled days", "{0} de {1} días programados"),

        // Identity status messages.
        ["IdentityNoServerPrompt"] = ("Create your local identity to begin. No account server is involved.", "Crea tu identidad local para empezar. No interviene ningún servidor de cuentas."),
        ["IdentityLoadFailed"] = ("Could not load the local identity: {0}", "No se pudo cargar la identidad local: {0}"),
        ["IdentityCreated"] = ("Identity created. Write down the recovery phrase, then confirm it.", "Identidad creada. Anota la frase de recuperación y confírmala."),
        ["IdentityCreateFailed"] = ("Could not create the local identity: {0}", "No se pudo crear la identidad local: {0}"),
        ["IdentityNeedsCreate"] = ("Create your local identity first.", "Crea primero tu identidad local."),
        ["DisplayNameSaved"] = ("Local display name saved.", "Nombre visible guardado."),
        ["DisplayNameSaveFailed"] = ("Could not save the display name: {0}", "No se pudo guardar el nombre visible: {0}"),
        ["InviteCreated"] = ("Signed invitation created. Share the link or QR code with your friend.", "Invitación firmada creada. Comparte el enlace o el código QR con tu amigo."),
        ["InviteCreateFailed"] = ("Could not create an invitation: {0}", "No se pudo crear una invitación: {0}"),
        ["InviteVerified"] = ("Invitation verified. Send the signed acceptance back to finish pairing.", "Invitación verificada. Envía la aceptación firmada para completar el emparejamiento."),
        ["InviteVerifyFailed"] = ("Could not accept the invitation: {0}", "No se pudo aceptar la invitación: {0}"),
        ["AcceptanceAdded"] = ("Verified and added {0} as a friend.", "Verificado y añadido {0} como amigo."),
        ["AcceptanceVerifyFailed"] = ("Could not verify the acceptance: {0}", "No se pudo verificar la aceptación: {0}"),
        ["BackupCreated"] = ("Encrypted backup created. Store it safely; the password cannot be recovered.", "Copia cifrada creada. Guárdala en un lugar seguro; la contraseña no se puede recuperar."),
        ["BackupCreateFailed"] = ("Could not export the identity backup: {0}", "No se pudo exportar la copia de la identidad: {0}"),
        ["PhraseConfirmed"] = ("Recovery phrase confirmed. Keep it somewhere secure and offline.", "Frase de recuperación confirmada. Guárdala en un lugar seguro y sin conexión."),
        ["PhraseRestored"] = ("Ed25519 identity restored from the recovery phrase.", "Identidad Ed25519 restaurada desde la frase de recuperación."),
        ["PhraseRestoreFailed"] = ("Could not restore the identity from the recovery phrase: {0}", "No se pudo restaurar la identidad desde la frase de recuperación: {0}"),
        ["BackupRestored"] = ("Identity restored. This replaces the identity on this device.", "Identidad restaurada. Esto reemplaza la identidad de este dispositivo."),
        ["BackupRestoreFailed"] = ("Could not restore the identity backup: {0}", "No se pudo restaurar la copia de la identidad: {0}"),
        ["QrNotFound"] = ("No HabitShare QR code was found in that image. Try a clearer screenshot.", "No se encontró ningún código QR de HabitShare en esa imagen. Prueba con una captura más nítida."),
        ["InviteNeeded"] = ("Add a friend with an invitation link before syncing.", "Añade un amigo con un enlace de invitación antes de sincronizar."),
        ["Syncing"] = ("Syncing encrypted habit snapshots...", "Sincronizando copias de hábitos cifradas..."),
        ["SyncFailed"] = ("Sync failed: {0}", "Error de sincronización: {0}"),
        ["SyncSignatureRejected"] = ("snapshot signature rejected", "firma de la copia rechazada"),
        ["SyncIdentityRejected"] = ("snapshot identity rejected", "identidad de la copia rechazada"),
        ["SyncRelayError"] = ("Relay: {0}", "Relay: {0}"),
        ["SyncShared"] = ("shared with {0} of {1} friend(s)", "compartido con {0} de {1} amigo(s)"),
        ["SyncReceived"] = ("received {0} update(s)", "recibidas {0} actualización(es)"),
        ["SyncNoUpdates"] = ("No new friend updates were available.", "No había nuevas actualizaciones de amigos."),
        ["SyncNoRelay"] = ("No relay answered. Check the connection and try again.", "Ningún relay respondió. Comprueba la conexión e inténtalo de nuevo."),
        ["RecoveryNotConfirmed"] = ("Write down and confirm the recovery phrase before sharing.", "Anota y confirma la frase de recuperación antes de compartir."),
        ["FriendMeta"] = ("{0}% · {1} check-ins", "{0}% · {1} registros"),
        ["FriendStreak"] = ("{0}-day streak", "racha de {0} días"),
        ["ArchivedBadge"] = ("Archived", "Archivado"),
        ["SharedAt"] = ("Shared {0:MMM d, HH:mm}", "Recibido {0:d MMM, HH:mm}"),
        ["InvalidInviteLink"] = ("The opened link is not a valid HabitShare invitation.", "El enlace abierto no es una invitación válida de HabitShare."),
        ["InviteOpened"] = ("Invitation link opened. Verify it before accepting.", "Enlace de invitación abierto. Verifícalo antes de aceptar."),
        ["InviteSavedNoIdentity"] = ("Invitation saved. Create your local identity first.", "Invitación guardada. Crea primero tu identidad local."),
        ["AcceptanceOpened"] = ("Friend acceptance link opened. Verify it to finish pairing.", "Enlace de aceptación de amigo abierto. Verifícalo para completar el emparejamiento."),
        ["AcceptanceSavedNoIdentity"] = ("Acceptance saved. Create your local identity first.", "Aceptación guardada. Crea primero tu identidad local."),
        ["UnsupportedLink"] = ("The opened HabitShare link has an unsupported type.", "El enlace de HabitShare abierto tiene un tipo no compatible."),
        ["InviteOwn"] = ("You cannot accept your own invitation.", "No puedes aceptar tu propia invitación."),
        ["InviteAlreadyAccepted"] = ("This invitation has already been accepted.", "Esta invitación ya se ha aceptado."),
        ["InviteUnknown"] = ("This invitation is unknown or has already been used.", "Esta invitación es desconocida o ya se ha usado."),
        ["InviteExpired"] = ("This invitation has expired or its acceptance timestamp is invalid.", "Esta invitación ha caducado o su fecha de aceptación no es válida."),
        ["AcceptanceWrongIdentity"] = ("The acceptance was not addressed to this identity.", "La aceptación no estaba dirigida a esta identidad."),
        ["InviteIncomplete"] = ("The invitation package is incomplete.", "El paquete de invitación está incompleto."),
        ["InviteInvalid"] = ("The invitation is invalid, expired, or has an invalid signature.", "La invitación no es válida, ha caducado o tiene una firma no válida."),
        ["InviteInvalidIdentity"] = ("The invitation contains invalid identity data.", "La invitación contiene datos de identidad no válidos."),
        ["AcceptanceIncomplete"] = ("The acceptance package is incomplete.", "El paquete de aceptación está incompleto."),
        ["AcceptanceInvalid"] = ("The acceptance package is invalid or has an invalid signature.", "El paquete de aceptación no es válido o tiene una firma no válida."),
        ["AcceptanceInvalidIdentity"] = ("The acceptance contains invalid identity data.", "La aceptación contiene datos de identidad no válidos."),
        ["AcceptanceOwn"] = ("An identity cannot accept its own invitation.", "Una identidad no puede aceptar su propia invitación."),
        ["FriendsFileEmpty"] = ("The local friends file is empty.", "El archivo local de amigos está vacío."),
        ["FriendsFileInvalidStructure"] = ("The local friends file has an invalid structure.", "El archivo local de amigos tiene una estructura no válida."),
        ["FriendsFileInvalid"] = ("The local friends file is invalid.", "El archivo local de amigos no es válido."),
        ["InviteEmptyOrLarge"] = ("The invitation package is empty or too large.", "El paquete de invitación está vacío o es demasiado grande."),
        ["LinkNoPackage"] = ("The link does not contain a signed data package.", "El enlace no contiene un paquete de datos firmado."),
        ["PackageEmpty"] = ("The signed data package is empty.", "El paquete de datos firmado está vacío."),
        ["PackageMalformed"] = ("The signed data package is malformed.", "El paquete de datos firmado está mal formado."),
        ["SignatureMalformed"] = ("The digital signature is malformed.", "La firma digital está mal formada."),
        ["InviteInvalidFormat"] = ("Paste a valid HabitShare {0} link.", "Pega un enlace de HabitShare {0} válido."),
        ["IdentityFieldInvalidLength"] = ("The local {0} has an invalid length.", "El campo local {0} tiene una longitud no válida."),
        ["IdentityFieldMalformed"] = ("The local {0} is malformed.", "El campo local {0} está mal formado."),
        ["BackupFieldInvalid"] = ("The backup {0} is invalid.", "El campo {0} de la copia no es válido."),
        ["BackupFieldInvalidLength"] = ("The backup {0} has an invalid length.", "El campo {0} de la copia tiene una longitud no válida."),
        ["BackupEmptyOrLarge"] = ("The backup is empty or too large.", "La copia está vacía o es demasiado grande."),
        ["BackupNotBase64"] = ("The backup is not valid base64 data.", "La copia no es un dato base64 válido."),
        ["BackupDataEmpty"] = ("The backup data is empty.", "Los datos de la copia están vacíos."),
        ["BackupUnsupported"] = ("The backup version or encryption settings are not supported.", "La versión de la copia o su cifrado no son compatibles."),
        ["PhraseRequired"] = ("Enter a 12- or 24-word BIP-39 recovery phrase.", "Introduce una frase de recuperación BIP-39 de 12 o 24 palabras."),
        ["PhraseWordCount"] = ("The recovery phrase must contain 12 or 24 valid English BIP-39 words.", "La frase de recuperación debe contener 12 o 24 palabras BIP-39 válidas en inglés."),
        ["PhraseInvalid"] = ("The recovery phrase is not a valid English BIP-39 phrase.", "La frase de recuperación no es una frase BIP-39 válida en inglés."),
        ["IdentityExists"] = ("A local identity already exists on this device.", "Ya existe una identidad local en este dispositivo."),
        ["IdentityMissing"] = ("No local identity exists yet.", "Aún no existe ninguna identidad local."),
        ["IdentityFileEmpty"] = ("The local identity file is empty.", "El archivo de identidad local está vacío."),
        ["IdentityFileInvalid"] = ("The local identity file is invalid.", "El archivo de identidad local no es válido."),
        ["IdentityVersionUnsupported"] = ("The local identity version is not supported.", "La versión de la identidad local no es compatible."),

        // Clipboard and file picker.
        ["ClipboardUnavailable"] = ("Clipboard is not available on this device.", "El portapapeles no está disponible en este dispositivo."),
        ["CopyFailed"] = ("Couldn't copy: {0}", "No se pudo copiar: {0}"),
        ["InvitationCopied"] = ("Invitation copied.", "Invitación copiada."),
        ["AcceptanceCopied"] = ("Acceptance copied.", "Aceptación copiada."),
        ["BackupCopied"] = ("Encrypted backup copied.", "Copia cifrada copiada."),
        ["RecoveryPhraseCopied"] = ("Recovery phrase copied. Treat clipboard contents as a secret.", "Frase de recuperación copiada. Trata el contenido del portapapeles como un secreto."),
        ["SeedPhraseCopied"] = ("Seed phrase copied. Treat clipboard contents as a secret.", "Frase semilla copiada. Trata el contenido del portapapeles como un secreto."),
        ["CreateFirst"] = ("Create the {0} first.", "Crea primero: {0}."),
        ["IdentityInvitationLabel"] = ("identity invitation", "la invitación de identidad"),
        ["IdentityAcceptanceLabel"] = ("identity acceptance", "la aceptación de identidad"),
        ["RecoveryPhraseLabel"] = ("recovery phrase", "la frase de recuperación"),
        ["EncryptedBackupLabel"] = ("encrypted backup", "la copia cifrada"),
        ["FilePickerUnavailable"] = ("The file picker is not available on this device.", "El selector de archivos no está disponible en este dispositivo."),
        ["ChooseQrImageTitle"] = ("Choose a HabitShare QR image", "Elige una imagen QR de HabitShare"),
        ["ImageReadFailed"] = ("Could not read that image: {0}", "No se pudo leer esa imagen: {0}"),

        // Share card text.
        ["ShareCardPick"] = ("Choose at least one habit to share.", "Elige al menos un hábito para compartir."),
        ["ShareCardHeader"] = ("---------- MY HABIT PROGRESS ----------", "---------- MI PROGRESO DE HÁBITOS ----------"),
        ["ShareCardHabit"] = ("• {0} — {1}% consistency over 30 days", "• {0} — {1}% de constancia en 30 días"),
        ["ShareCardWeek"] = ("  {0} · {1}/{2} this week · {3}-day streak", "  {0} · {1}/{2} esta semana · racha de {3} días"),
        ["ShareCardFooter"] = ("Progress over perfection. Let's keep showing up.", "Progreso antes que perfección. Sigamos apareciendo."),

        // Daily quotes.
        ["Quote1"] = ("Small steps, repeated, become who you are.", "Los pequeños pasos, repetidos, se convierten en quienes somos."),
        ["Quote2"] = ("Progress over perfection.", "Progreso antes que perfección."),
        ["Quote3"] = ("You do not have to be perfect, just consistent.", "No tienes que ser perfecto, solo constante."),
        ["Quote4"] = ("One check-in at a time.", "Un registro cada vez."),
        ["Quote5"] = ("Show up, especially on the ordinary days.", "Aparece, sobre todo en los días corrientes."),
        ["Quote6"] = ("The streak is a tool, not a scoreboard.", "La racha es una herramienta, no un marcador."),
        ["Quote7"] = ("Make the next right choice.", "Toma la siguiente decisión correcta.")
    };
}
