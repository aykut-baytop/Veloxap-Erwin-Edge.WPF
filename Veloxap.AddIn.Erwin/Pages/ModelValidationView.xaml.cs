using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Forms.Integration;
using Forms = System.Windows.Forms;
using Veloxap.AddIn.Erwin.Models;
using Veloxap.AddIn.Erwin.Services;

namespace Veloxap.AddIn.Erwin.Pages
{
    public partial class ModelValidationView : UserControl
    {
        private ModelInfo modelInfo;
        private List<string> validationRules;
        private List<Rule> validationRuleItems;
        private readonly RuleService ruleService;
        private readonly string catalogName;
        private readonly string catalogLongId;
        private readonly Func<ModelInfo> fullModelLoader;
        private bool isChangePreviewReady;
        private int alterDdlRequestId;
        private TableUdpStartupApplyResult tableUdpStartupResult;
        private bool isInitializing;
        private bool isUpdatingTargetVersion;
        private bool isValidationOk;
        private bool isValidationRunning;
        private bool isSendingApproval;
        private bool isTableUdpStartupRunning;
        private bool hasLoadedFullModel;

        private bool CanSendApproval =>
            isValidationOk && isChangePreviewReady && !isValidationRunning && !isSendingApproval;

        public ModelValidationView()
            : this(null, null, null, null, null)
        {
        }

        internal ModelValidationView(ModelInfo modelInfo, IEnumerable<string> validationRules)
            : this(modelInfo, validationRules, null, null, null, null, false)
        {
        }

        internal ModelValidationView(ModelInfo modelInfo, IEnumerable<string> validationRules, RuleService ruleService)
            : this(modelInfo, validationRules, ruleService, null, null, null, false)
        {
        }

        internal ModelValidationView(
            ModelInfo modelInfo,
            IEnumerable<string> validationRules,
            RuleService ruleService,
            string catalogName,
            string catalogLongId)
            : this(modelInfo, validationRules, ruleService, catalogName, catalogLongId, null, false)
        {
        }

        internal ModelValidationView(
            ModelInfo modelInfo,
            IEnumerable<string> validationRules,
            RuleService ruleService,
            string catalogName,
            string catalogLongId,
            IEnumerable<Rule> validationRuleItems,
            bool showRulesTab)
            : this(
                modelInfo,
                validationRules,
                ruleService,
                catalogName,
                catalogLongId,
                validationRuleItems,
                showRulesTab,
                null,
                false)
        {
        }

        internal ModelValidationView(
            ModelInfo modelInfo,
            IEnumerable<string> validationRules,
            RuleService ruleService,
            string catalogName,
            string catalogLongId,
            IEnumerable<Rule> validationRuleItems,
            bool showRulesTab,
            TableUdpStartupApplyResult tableUdpStartupResult,
            bool isTableUdpStartupRunning)
            : this(
                modelInfo,
                validationRules,
                ruleService,
                catalogName,
                catalogLongId,
                validationRuleItems,
                showRulesTab,
                tableUdpStartupResult,
                isTableUdpStartupRunning,
                null)
        {
        }

        internal ModelValidationView(
            ModelInfo modelInfo,
            IEnumerable<string> validationRules,
            RuleService ruleService,
            string catalogName,
            string catalogLongId,
            IEnumerable<Rule> validationRuleItems,
            bool showRulesTab,
            TableUdpStartupApplyResult tableUdpStartupResult,
            bool isTableUdpStartupRunning,
            Func<ModelInfo> fullModelLoader)
        {
            InitializeComponent();

            this.modelInfo = modelInfo;
            this.validationRules = validationRules?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
                ?? new List<string>();
            this.validationRuleItems = validationRuleItems?.Where(rule => rule != null).ToList()
                ?? new List<Rule>();
            this.ruleService = ruleService;
            this.catalogName = catalogName;
            this.catalogLongId = catalogLongId;
            this.fullModelLoader = fullModelLoader;
            this.tableUdpStartupResult = tableUdpStartupResult;
            this.isTableUdpStartupRunning = isTableUdpStartupRunning;
            hasLoadedFullModel = fullModelLoader == null || HasModelObjects(modelInfo);

            LoadValidationRulesTab();
            //UpdateTableUdpStartupResultPanel();
            if (showRulesTab)
                validationTabs.SelectedItem = tabValidationRules;

            LoadVersionSelectors();
            ResetValidationState("Validasyon bekleniyor.");
        }

        internal void SetTableUdpStartupResult(
            TableUdpStartupApplyResult result,
            bool isRunning)
        {
            tableUdpStartupResult = result;
            isTableUdpStartupRunning = isRunning;
            //UpdateTableUdpStartupResultPanel();
        }

        internal void SetValidationRules(
            IEnumerable<string> validationRules,
            IEnumerable<Rule> validationRuleItems)
        {
            this.validationRules = validationRules?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList()
                ?? new List<string>();
            this.validationRuleItems = validationRuleItems?.Where(rule => rule != null).ToList()
                ?? new List<Rule>();

            LoadValidationRulesTab();
            ResetValidationState("Validasyon bekleniyor.");
        }

        private void LoadValidationRulesTab()
        {
            if (validationRulesView == null)
                return;

            validationRulesView.LoadRules(validationRuleItems);
        }

        private void LoadVersionSelectors()
        {
            isInitializing = true;

            var versions = LoadAvailableVersions(modelInfo);
            cmbSourceVersion.ItemsSource = versions;
            cmbTargetVersion.ItemsSource = versions.ToList();

            if (versions.Count > 0)
            {
                cmbSourceVersion.SelectedIndex = 0;
                SelectPreviousTargetVersion();
            }

            isInitializing = false;
            _ = RefreshAlterDdlPreviewAsync();
        }

        private async void VersionSelection_Changed(object sender, SelectionChangedEventArgs e)
        {
           if (isInitializing || isUpdatingTargetVersion)
               return;

           if (sender == cmbSourceVersion)
               SelectPreviousTargetVersion();

           ResetValidationState("Versiyon secimi degisti. Validasyon tekrar calistirilmali.");
           await RefreshAlterDdlPreviewAsync();
        }

        private async void BtnRunValidation_Click(object sender, RoutedEventArgs e)
        {
            await RunValidationAsync();
        }

        private async void BtnSendApproval_Click(object sender, RoutedEventArgs e)
        {
            await SendApprovalAsync();
        }

        private async Task SendApprovalAsync()
        {
            if (!CanSendApproval)
                return;

            if (ruleService == null)
            {
                SetStatus("Approval servisi kullanilabilir degil.");
                return;
            }

            var sourceVersion = cmbSourceVersion.SelectedItem as VersionOption;
            if (sourceVersion == null)
            {
                SetStatus("Onaya gondermek icin kaynak versiyon secilmeli.");
                return;
            }

            if (!int.TryParse(sourceVersion.VersionNo, out int versionId))
            {
                SetStatus("Kaynak versiyon numarasi okunamadi.");
                return;
            }

            int targetVersionId = versionId - 1;
            if (targetVersionId < 1)
            {
                SetStatus("Onaya gondermek icin onceki hedef versiyon bulunamadi.");
                return;
            }

            string cName = ResolveCatalogName();
            string cLongId = ResolveCatalogLongId(sourceVersion);

            if (string.IsNullOrWhiteSpace(cName) || string.IsNullOrWhiteSpace(cLongId))
            {
                SetStatus("Onaya gondermek icin cName veya cLongId okunamadi.");
                return;
            }

            int requestId = alterDdlRequestId;
            CatalogVersionOwnerInfo catalogVersion = await GetOwnedCatalogVersionAsync(cLongId, sourceVersion);
            if (catalogVersion == null)
                return;

            if (!await EnsureFullModelLoadedAsync())
                return;

            if (requestId != alterDdlRequestId || !CanSendApproval)
                return;

            string preview = txtAlterDdl.Text;
            string description = PromptForValidationDescription(out string jiraNo);
            if (description == null)
            {
                SetStatus("Onaya gonderme iptal edildi.");
                return;
            }

            try
            {
                isSendingApproval = true;
                SetApprovalBusy(true);
                validationTabs.SelectedItem = tabValidationResults;
                SetStatus("Jira No kaydi ve onay metni hazirlaniyor...");

                string ddl = CombineDdlPrefix("-- Jira No: " + jiraNo, preview);

                if (!long.TryParse(catalogVersion.ContainerId, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out long modelId) || modelId <= 0)
                {
                    throw new InvalidOperationException("Jira No kaydi icin MART model ID'si okunamadi.");
                }

                string modelPath = ExtractAlterDdlPath(sourceVersion.Locator);
                if (string.IsNullOrWhiteSpace(modelPath))
                    throw new InvalidOperationException("Jira No kaydi icin MART model yolu okunamadi.");

                var jiraUdp = new CustomUdpModel
                {
                    ModelVersion = versionId,
                    ModelId = modelId,
                    ModelPath = modelPath,
                    UdpName = "Jira_No",
                    UdpVal = jiraNo,
                    Type = "TICKET",
                    ParentObject = "Model",
                    Object = Guid.NewGuid().ToString("N"),
                    Environment = "dev"
                };

                SetStatus("Jira No kaydedilerek onaya gonderiliyor...");

                ApprovalStartResult response = await ruleService.StartApprovalByCatalogAsync(
                    RuleApiSettings.GetApprovalStartByCatalogUrl(),
                    cName,
                    cLongId,
                    versionId,
                    targetVersionId,
                    description,
                    ddl,
                    jiraUdp);

                if (response != null && !response.Success)
                {
                    string message = string.IsNullOrWhiteSpace(response.Message)
                        ? "Approval servisi basarisiz dondu."
                        : response.Message;

                    SetStatus("Onaya gonderme basarisiz: " + message);
                    txtValidationResults.Text = message;
                    return;
                }

                string successMessage = response == null || string.IsNullOrWhiteSpace(response.Message)
                    ? "Onaya gonderildi"
                    : response.Message;

                SetStatus(successMessage);
                //SetStatus(
                //    "Onaya gonderildi. cName: " + cName +
                //    ", cLongId: " + cLongId +
                //    ", versionId: " + versionId +
                //    ", targetVersionId: " + targetVersionId +
                //    ", responseLength: " + (response == null ? 0 : response.RawResponse.Length) + ".");
            }
            catch (Exception ex)
            {
                SetStatus("Onaya gonderme istegi sirasinda hata olustu: " + ex.Message);
                txtValidationResults.Text = ex.Message;
            }
            finally
            {
                isSendingApproval = false;
                SetApprovalBusy(false);
            }
        }

        private async Task<CatalogVersionOwnerInfo> GetOwnedCatalogVersionAsync(
            string cLongId,
            VersionOption sourceVersion)
        {
            try
            {
                CatalogVersionOwnerInfo ownerInfo = await ruleService.GetCatalogVersionOwnerAsync(
                    RuleApiSettings.GetMartCatalogVersionsUrlTemplate(),
                    cLongId,
                    "Version " + sourceVersion.VersionNo,
                    sourceVersion.VersionNo);

                string versionOwner = ownerInfo == null ? string.Empty : ownerInfo.CreatedBy_Long;
                string authenticatedUserName = "";

                try
                {
                    authenticatedUserName = await ruleService.GetAuthenticatedUserNameAsync();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("ME api USER okunamadı");
                }

                ApiTraceLogger.Info("versionOwner : " + versionOwner);
                ApiTraceLogger.Info("authenticatedUserName : " + authenticatedUserName);

                if (NamesMatch(versionOwner, authenticatedUserName))
                    return ownerInfo;

                string displayedOwner = string.IsNullOrWhiteSpace(versionOwner)
                    ? "Bilinmeyen"
                    : versionOwner.Trim();
                string warningMessage =
                    "Versiyon sahibi \"" + displayedOwner +
                    "\" kullanıcısı olduğundan onay'a gönderme işleminize devam edilemedi";

                SetStatus(warningMessage);
                MessageBox.Show(
                    warningMessage,
                    "Onaya Gönder",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return null;
            }
            catch (Exception ex)
            {
                string warningMessage = "Versiyon sahibi kontrol edilemedi: " + ex.Message;
                SetStatus(warningMessage);
                MessageBox.Show(
                    warningMessage,
                    "Onaya Gönder",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return null;
            }
        }

        private static bool NamesMatch(string left, string right)
        {
            string normalizedLeft = NormalizeUserName(left);
            string normalizedRight = NormalizeUserName(right);

            return !string.IsNullOrWhiteSpace(normalizedLeft) &&
                   !string.IsNullOrWhiteSpace(normalizedRight) &&
                   string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeUserName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            string normalized = value.Trim();
            int domainIndex = normalized.LastIndexOf('\\');
            if (domainIndex >= 0 && domainIndex < normalized.Length - 1)
                normalized = normalized.Substring(domainIndex + 1);

            int mailIndex = normalized.IndexOf('@');
            if (mailIndex > 0)
                normalized = normalized.Substring(0, mailIndex);

            return normalized.Trim();
        }

        private async Task<string> BuildApprovalDdlTextAsync(string existingDdl)
        {
            TableUdpApprovalScriptResult result = await Task.Run(() =>
                TableUdpSecurityService.BuildApprovalScript(modelInfo));

            if (result == null || string.IsNullOrWhiteSpace(result.ScriptText))
                return existingDdl ?? string.Empty;

            SetStatus(
                result.ChangeCount +
                " UDP farki onay metninin basina eklendi. Onaya gonderiliyor...");

            return CombineDdlPrefix(result.ScriptText, existingDdl);
        }

        private static string CombineDdlPrefix(string prefix, string existingDdl)
        {
            if (string.IsNullOrWhiteSpace(prefix))
                return existingDdl ?? string.Empty;

            if (string.IsNullOrWhiteSpace(existingDdl))
                return prefix.TrimEnd();

            return prefix.TrimEnd() +
                   Environment.NewLine +
                   Environment.NewLine +
                   existingDdl.TrimStart();
        }

        private string PromptForValidationDescription(out string jiraNo)
        {
            jiraNo = null;
            var hostSource = PresentationSource.FromVisual(this) as HwndSource;
            var owner = hostSource == null
                ? null
                : Forms.Control.FromChildHandle(hostSource.Handle)?.FindForm();

            var root = new Grid
            {
                Margin = new Thickness(16)
            };

            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var jiraNoLabel = new TextBlock
            {
                Text = "Jira No (zorunlu)",
                Margin = new Thickness(0, 0, 0, 8)
            };

            var jiraNoBox = new TextBox
            {
                AcceptsReturn = false,
                MinHeight = 28,
                Margin = new Thickness(0, 0, 0, 12)
            };

            var label = new TextBlock
            {
                Text = "Onay'a gondermek icin aciklama giriniz. (Min. 5 karakter)",
                Margin = new Thickness(0, 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };

            var descriptionBox = new TextBox
            {
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MinHeight = 100
            };

            var validationMessage = new TextBlock
            {
                Foreground = System.Windows.Media.Brushes.Firebrick,
                Margin = new Thickness(0, 8, 0, 0),
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            var cancelButton = new Button
            {
                Content = "Iptal",
                Width = 86,
                Height = 30,
                Margin = new Thickness(0, 0, 8, 0)
            };

            var okButton = new Button
            {
                Content = "Tamam",
                Width = 86,
                Height = 30,
                IsEnabled = false
            };

            TextChangedEventHandler onInputChanged = (sender, args) =>
            {
                okButton.IsEnabled = !string.IsNullOrWhiteSpace(jiraNoBox.Text) &&
                                     !string.IsNullOrWhiteSpace(descriptionBox.Text);
                validationMessage.Visibility = Visibility.Collapsed;
            };

            jiraNoBox.TextChanged += onInputChanged;
            descriptionBox.TextChanged += onInputChanged;

            Action<Forms.Form> confirm = dialog =>
            {
                if (string.IsNullOrWhiteSpace(jiraNoBox.Text))
                {
                    validationMessage.Text = "Jira No zorunludur.";
                    validationMessage.Visibility = Visibility.Visible;
                    jiraNoBox.Focus();
                    jiraNoBox.SelectAll();
                    return;
                }

                if (string.IsNullOrWhiteSpace(descriptionBox.Text) || descriptionBox.Text.Trim().Length <= 5)
                {
                    validationMessage.Text = "Lutfen daha uzun bir aciklama girin.";
                    validationMessage.Visibility = Visibility.Visible;
                    descriptionBox.Focus();
                    descriptionBox.SelectAll();
                    return;
                }

                dialog.DialogResult = Forms.DialogResult.OK;
            };

            buttons.Children.Add(cancelButton);
            buttons.Children.Add(okButton);

            Grid.SetRow(jiraNoLabel, 0);
            Grid.SetRow(jiraNoBox, 1);
            Grid.SetRow(label, 2);
            Grid.SetRow(descriptionBox, 3);
            Grid.SetRow(validationMessage, 4);
            Grid.SetRow(buttons, 5);

            root.Children.Add(jiraNoLabel);
            root.Children.Add(jiraNoBox);
            root.Children.Add(label);
            root.Children.Add(descriptionBox);
            root.Children.Add(validationMessage);
            root.Children.Add(buttons);

            using (var dialog = new Forms.Form
            {
                Text = "Onay talebi",
                Size = new System.Drawing.Size(460, 360),
                AutoScaleMode = Forms.AutoScaleMode.None,
                FormBorderStyle = Forms.FormBorderStyle.FixedDialog,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                StartPosition = owner == null
                    ? Forms.FormStartPosition.CenterScreen
                    : Forms.FormStartPosition.CenterParent,
                Icon = System.Drawing.SystemIcons.Application
            })
            using (var wpfHost = new ElementHost { Dock = Forms.DockStyle.Fill, Child = root })
            {
                dialog.Controls.Add(wpfHost);
                cancelButton.Click += (sender, args) => dialog.DialogResult = Forms.DialogResult.Cancel;
                okButton.Click += (sender, args) => confirm(dialog);
                root.Loaded += (sender, args) => Keyboard.Focus(jiraNoBox);
                root.PreviewKeyDown += (sender, args) =>
                {
                    if (args.Key == Key.Escape)
                    {
                        dialog.DialogResult = Forms.DialogResult.Cancel;
                        args.Handled = true;
                    }
                    else if (args.Key == Key.Enter && !descriptionBox.IsKeyboardFocusWithin && okButton.IsEnabled)
                    {
                        confirm(dialog);
                        args.Handled = true;
                    }
                };

                if (dialog.ShowDialog(owner) != Forms.DialogResult.OK)
                    return null;

                jiraNo = jiraNoBox.Text.Trim();
                return descriptionBox.Text.Trim();
            }
        }

        private async Task RunValidationAsync()
        {
            if (isValidationRunning)
                return;

            int requestId = alterDdlRequestId;
            try
            {
                isValidationRunning = true;
                SetValidationBusy(true);

                if (!await EnsureFullModelLoadedAsync())
                    return;

                if (modelInfo == null)
                {
                    ResetValidationState("Secili model bulunamadi.");
                    txtValidationResults.Text = "Validasyon calistirmak icin once bir model secilmeli.";
                    return;
                }

                var rules = GetValidationRules().ToList();
                if (rules.Count == 0)
                {
                    ResetValidationState("Validasyon kurali bulunamadi.");
                    txtValidationResults.Text =
                        "Kural listesi bos. ValidationRulesView veya kalici kural kaynagi baglandiginda bu test calisacak.";
                    return;
                }

                SetStatus("Validasyon calisiyor...");
                var issues = await Task.Run(() =>
                    CrossRuleValidationEngine_V2.Validate(modelInfo, rules, runParallel: true));

                if (requestId != alterDdlRequestId)
                    return;

                isValidationOk = issues.Count == 0;
                txtValidationResults.Text = FormatValidationResults(issues);
                validationTabs.SelectedItem = tabValidationResults;
                SetStatus(FormatValidationSummary(issues));
            }
            catch (Exception ex)
            {
                ResetValidationState("Validasyon sirasinda hata olustu.");
                txtValidationResults.Text = ex.ToString();
            }
            finally
            {
                isValidationRunning = false;
                SetValidationBusy(false);
            }
        }

        private async Task<bool> EnsureFullModelLoadedAsync()
        {
            if (hasLoadedFullModel || fullModelLoader == null)
                return modelInfo != null;

            try
            {
                SetStatus("Tam model validasyon icin yukleniyor...");
                await Task.Delay(1);

                ModelInfo loadedModel = fullModelLoader();
                if (loadedModel != null)
                    modelInfo = loadedModel;

                hasLoadedFullModel = true;
                return modelInfo != null;
            }
            catch (Exception ex)
            {
                ResetValidationState("Tam model yuklenirken hata olustu.");
                txtValidationResults.Text = ex.ToString();
                return false;
            }
        }

        private static bool HasModelObjects(ModelInfo modelInfo)
        {
            var modelObjects = modelInfo?.getoModelObject();
            return modelObjects != null && modelObjects.Count > 0;
        }

        private IEnumerable<string> GetValidationRules()
        {
            if (validationRules.Count > 0)
                return validationRules;

            return validationRuleItems
                .Select(rule => rule.RuleText)
                .Where(ruleText => !string.IsNullOrWhiteSpace(ruleText));
        }

        private static string FormatValidationResults(IReadOnlyCollection<CrossValidationIssue> issues)
        {
            if (issues == null || issues.Count == 0)
                return "Validasyon hatasi bulunamadi.";

            var builder = new StringBuilder();
            int index = 1;

            foreach (var issue in issues)
            {
                builder.AppendLine($"{index}. {issue.Message}");
                builder.AppendLine($"   Kural: {issue.RuleText}");
                builder.AppendLine($"   Nesne: {issue.CheckObjectPath}");
                builder.AppendLine($"   Property: {issue.PropertyName}");
                builder.AppendLine($"   Beklenen: {issue.ExpectedValue}");
                builder.AppendLine($"   Gercek: {issue.ActualValue}");
                builder.AppendLine();
                index++;
            }

            return builder.ToString();
        }

        private const string ApprovalReadyMessage = "Validasyon basarili. Onaya gonderilebilir.";

        private string FormatValidationSummary(IReadOnlyCollection<CrossValidationIssue> issues)
        {
            if (issues == null || issues.Count == 0)
                return isChangePreviewReady
                    ? ApprovalReadyMessage
                    : "Validasyon başarılı. Alter DDL ve UDP sonuçları bekleniyor.";

            var builder = new StringBuilder();
            builder.AppendLine($"Validasyon tamamlandi. {issues.Count} hata bulundu.");

            foreach (var issue in issues.Take(3))
                builder.AppendLine("- " + (issue.CheckObjectPath ?? issue.Message));

            if (issues.Count > 3)
                builder.AppendLine("Detaylar Validasyon Sonuclari sekmesinde.");

            return builder.ToString();
        }

        private async Task RefreshAlterDdlPreviewAsync()
        {
            int requestId = ++alterDdlRequestId;
            var sourceVersion = cmbSourceVersion.SelectedItem as VersionOption;
            var targetVersion = cmbTargetVersion.SelectedItem as VersionOption;
            isChangePreviewReady = false;
            btnSendApproval.IsEnabled = false;

            if (sourceVersion == null)
            {
                txtAlterDdl.Text = "Kaynak versiyon secimi bekleniyor.";
                return;
            }

            txtAlterDdl.Text = "UDP degisiklikleri ve MART Alter DDL metni yukleniyor...";

            Task<string> ddlTask = RequestAlterDdlFromApiAsync(sourceVersion);
            Task<UdpDiffResult> udpDiffTask = targetVersion == null
                ? Task.FromResult(new UdpDiffResult(false, "UDP farki icin hedef versiyon secilmeli.", null))
                : RequestUdpDiffFromApiAsync(sourceVersion, targetVersion);

            string ddl = string.Empty;
            string ddlError = null;
            try
            {
                ddl = await ddlTask;
            }
            catch (Exception ex)
            {
                ddlError = ex.Message;
            }

            UdpDiffResult udpDiff;
            try
            {
                udpDiff = await udpDiffTask;
            }
            catch (Exception ex)
            {
                udpDiff = new UdpDiffResult(false, ex.Message, null);
            }

            if (requestId != alterDdlRequestId)
                return;

            string ddlText = ddlError != null
                ? "MART Alter DDL metni alinamadi." + Environment.NewLine + ddlError
                : string.IsNullOrWhiteSpace(ddl)
                    ? BuildAlterDdlPlaceholder(sourceVersion)
                    : ddl;
            txtAlterDdl.Text = CombineUdpDiffAndDdl(udpDiff, ddlText);

            isChangePreviewReady = true;
            btnSendApproval.IsEnabled = CanSendApproval;

            if (CanSendApproval)
                SetStatus(ApprovalReadyMessage);
            else if (ddlError != null)
                SetStatus("Alter DDL istegi sirasinda hata olustu: " + ddlError);
            else if (string.IsNullOrWhiteSpace(ddl))
                SetStatus("Secili versiyon icin MART Alter DDL cevabi bos dondu.");
            else
                SetStatus(udpDiff != null && udpDiff.Success
                    ? "MART Alter DDL ve UDP degisiklikleri hazirlandi."
                    : "MART Alter DDL hazirlandi. UDP degisiklikleri alinamadi.");
        }

        private async Task<string> RequestAlterDdlFromApiAsync(VersionOption sourceVersion)
        {
            if (ruleService == null)
                throw new InvalidOperationException("MART Alter DDL servisi kullanilabilir degil.");

            if (!int.TryParse(sourceVersion.VersionNo, out int sourceVNo) || sourceVNo < 1)
                throw new InvalidOperationException("Kaynak versiyon numarasi okunamadi.");

            string cLongId = ResolveCatalogLongId(sourceVersion);
            if (string.IsNullOrWhiteSpace(cLongId))
                throw new InvalidOperationException("Alter DDL icin model cLongId degeri okunamadi.");

            // The DDL endpoint expects the stored version's numeric ID, not its version number or cLongId.
            CatalogVersionOwnerInfo version = await ruleService.GetCatalogVersionOwnerAsync(
                RuleApiSettings.GetMartCatalogVersionsUrlTemplate(),
                cLongId,
                "Version " + sourceVNo,
                sourceVersion.VersionNo);

            if (!int.TryParse(version.VersionId, out int versionId) || versionId <= 0)
                throw new InvalidOperationException("Alter DDL icin MART versiyon ID'si okunamadi.");

            return await ruleService.GetAlterDdlAsync(
                RuleApiSettings.GetAlterDdlUrl(),
                long.Parse(version.ContainerId));
        }

        private async Task<UdpDiffResult> RequestUdpDiffFromApiAsync(
            VersionOption sourceVersion,
            VersionOption targetVersion)
        {
            if (ruleService == null)
                return new UdpDiffResult(false, "UDP fark servisi kullanilabilir degil.", null);

            if (!int.TryParse(sourceVersion.VersionNo, out int sourceVNo))
                throw new InvalidOperationException("UDP farki icin kaynak versiyon numarasi okunamadi.");

            if (!int.TryParse(targetVersion.VersionNo, out int targetVNo))
                throw new InvalidOperationException("UDP farki icin hedef versiyon numarasi okunamadi.");

            string catalogPath = ExtractAlterDdlPath(sourceVersion.Locator);
            if (string.IsNullOrWhiteSpace(catalogPath))
                throw new InvalidOperationException("UDP farki icin katalog yolu secili modelden okunamadi.");

            string resolvedCatalogName = ResolveCatalogName();
            if (string.IsNullOrWhiteSpace(resolvedCatalogName))
                throw new InvalidOperationException("UDP farki icin katalog adi okunamadi.");

            UdpDiffResult result = await ruleService.GetUdpDiffAsync(
                RuleApiSettings.GetUdpDiffUrl(),
                catalogPath.Split('/').LastOrDefault(),
                catalogPath,
                sourceVNo,
                targetVNo);

            return result;
        }

        private void SelectPreviousTargetVersion()
        {
            var sourceVersion = cmbSourceVersion.SelectedItem as VersionOption;
            if (sourceVersion == null || !int.TryParse(sourceVersion.VersionNo, out int sourceVNo))
                return;

            string targetVersionNo = (sourceVNo - 1).ToString();
            var targetVersion = cmbTargetVersion.Items
                .OfType<VersionOption>()
                .FirstOrDefault(option => string.Equals(
                    option.VersionNo,
                    targetVersionNo,
                    StringComparison.OrdinalIgnoreCase));

            if (targetVersion == null)
                return;

            try
            {
                isUpdatingTargetVersion = true;
                cmbTargetVersion.SelectedItem = targetVersion;
            }
            finally
            {
                isUpdatingTargetVersion = false;
            }
        }

        private static string ExtractAlterDdlPath(string locator)
        {
            if (string.IsNullOrWhiteSpace(locator))
                return string.Empty;

            string value = locator.Trim();
            int start = value.IndexOf("Mart//", StringComparison.OrdinalIgnoreCase);

            if (start < 0)
                start = value.IndexOf("Mart/", StringComparison.OrdinalIgnoreCase);

            if (start < 0)
                start = 0;

            int end = value.IndexOf('?', start);
            if (end < 0)
                end = value.Length;

            if (end <= start)
                return string.Empty;

            string path = value.Substring(start, end - start).Trim(' ', '(', ')');
            while (path.Contains("//"))
                path = path.Replace("//", "/");

            return Uri.UnescapeDataString(path);
        }

        private static string BuildAlterDdlPlaceholder(VersionOption sourceVersion)
        {
            var builder = new StringBuilder();

            builder.AppendLine("Secili versiyon icin MART'ta kayitli Alter DDL metni bulunamadi.");
            builder.AppendLine();
            builder.AppendLine($"Kaynak: {sourceVersion.DisplayName}");

            return builder.ToString();
        }

        private static string CombineUdpDiffAndDdl(UdpDiffResult udpDiff, string ddl)
        {
            return FormatUdpDiffForDisplay(udpDiff).TrimEnd() +
                   Environment.NewLine + Environment.NewLine +
                   "----------------------------------------" +
                   Environment.NewLine +
                   "ALTER DDL" +
                   Environment.NewLine +
                   "----------------------------------------" +
                   Environment.NewLine +
                   (ddl ?? string.Empty);
        }

        private static string FormatUdpDiffForDisplay(UdpDiffResult result)
        {
            var builder = new StringBuilder();
            builder.AppendLine("UDP DEGISIKLIKLERI");
            builder.AppendLine("----------------------------------------");

            if (result == null)
            {
                builder.AppendLine("UDP degisiklik bilgisi alinamadi.");
                return builder.ToString();
            }

            if (!result.Success)
            {
                builder.AppendLine("UDP degisiklik bilgisi alinamadi.");
                if (!string.IsNullOrWhiteSpace(result.Message))
                    builder.AppendLine("Mesaj: " + result.Message);

                return builder.ToString();
            }

            if (result.Items == null || result.Items.Count == 0)
            {
                builder.AppendLine("UDP degisikligi bulunamadi.");
                if (!string.IsNullOrWhiteSpace(result.Message))
                    builder.AppendLine("Mesaj: " + result.Message);

                return builder.ToString();
            }

            builder.AppendLine("Toplam UDP degisikligi: " + result.Items.Count);
            builder.AppendLine();

            for (int index = 0; index < result.Items.Count; index++)
            {
                UdpDiffItem item = result.Items[index];
                builder.AppendLine((index + 1) + ". UDP Degisikligi");
                AppendUdpDiffField(builder, "Degisiklik tipi", item.ChangeType);
                AppendUdpDiffField(builder, "Degisiklik nedeni", item.ChangeReason);
                AppendUdpDiffField(builder, "Nesne tipi", item.ObjectType);
                AppendUdpDiffField(builder, "Model", item.ModelName);
                AppendUdpDiffField(builder, "Tablo", item.TableName);
                AppendUdpDiffField(builder, "Kolon", item.ColumnName);
                AppendUdpDiffField(builder, "UDP adi", item.UdpName?.Split('.')?.LastOrDefault());
                AppendUdpDiffField(builder, "Onceki icerik", item.PreviousContent);
                AppendUdpDiffField(builder, "Guncel icerik", item.CurrentContent);

                if (index < result.Items.Count - 1)
                    builder.AppendLine();
            }

            return builder.ToString();
        }

        private static void AppendUdpDiffField(StringBuilder builder, string label, string value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                builder.AppendLine("  " + label + ": " + value);
        }

        private void ResetValidationState(string message)
        {
            isValidationOk = false;
            btnSendApproval.IsEnabled = false;
            SetStatus(message);
        }

        private void SetApprovalBusy(bool value)
        {
            if (btnRunValidation != null)
                btnRunValidation.IsEnabled = !value;

            if (btnSendApproval != null)
                btnSendApproval.IsEnabled = CanSendApproval;

            if (approvalBusyBar != null)
                approvalBusyBar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;

            Mouse.OverrideCursor = value ? Cursors.Wait : null;
        }

        private void SetValidationBusy(bool value)
        {
            if (btnRunValidation != null)
                btnRunValidation.IsEnabled = !value;

            if (btnSendApproval != null)
                btnSendApproval.IsEnabled = CanSendApproval;

            if (approvalBusyBar != null)
                approvalBusyBar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;

            Mouse.OverrideCursor = value ? Cursors.Wait : null;
        }

        private void SetStatus(string message)
        {
            string statusMessage = NormalizeStatusMessage(message);
            txtStatusMessage.Text = statusMessage;
            txtStatusMessage.Foreground = ResolveStatusForeground(statusMessage);
        }

        //private void UpdateTableUdpStartupResultPanel()
        //{
        //    if (tableUdpResultPanel == null ||
        //        txtTableUdpResultStatus == null ||
        //        tableUdpResultItems == null)
        //    {
        //        return;
        //    }

        //    if (isTableUdpStartupRunning)
        //    {
        //        tableUdpResultPanel.Visibility = Visibility.Visible;
        //        txtTableUdpResultStatus.Text = "Acilis islemleri calisiyor...";
        //        txtTableUdpResultStatus.Foreground = new SolidColorBrush(Color.FromRgb(75, 85, 99));
        //        tableUdpResultItems.ItemsSource = null;
        //        return;
        //    }

        //    if (tableUdpStartupResult == null)
        //    {
        //        tableUdpResultPanel.Visibility = Visibility.Collapsed;
        //        tableUdpResultItems.ItemsSource = null;
        //        return;
        //    }

        //    string summary = tableUdpStartupResult.ToSummaryLine();
        //    tableUdpResultPanel.Visibility = Visibility.Visible;
        //    txtTableUdpResultStatus.Text = summary;
        //    txtTableUdpResultStatus.Foreground = ResolveStatusForeground(
        //        tableUdpStartupResult.HasErrors ? summary + " hata" : summary + " basarili");
        //    tableUdpResultItems.ItemsSource = tableUdpStartupResult.Operations;
        //}

        private static string NormalizeStatusMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return string.Empty;

            return Regex.Replace(message.Trim(), @"\s*\r?\n\s*", "  ");
        }

        private static Brush ResolveStatusForeground(string message)
        {
            if (ContainsAny(message, "hata", "basarisiz", "başarısız", "bulunamadi", "okunamadi", "iptal", "bos dondu", "kullanilabilir degil"))
                return new SolidColorBrush(Color.FromRgb(185, 28, 28));

            if (ContainsAny(message, "basarili", "gonderildi", "hazirlandi", "onaya gonderilebilir"))
                return new SolidColorBrush(Color.FromRgb(4, 120, 87));

            return new SolidColorBrush(Color.FromRgb(75, 85, 99));
        }

        private static bool ContainsAny(string value, params string[] terms)
        {
            if (string.IsNullOrEmpty(value) || terms == null)
                return false;

            return terms.Any(term => value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private string ResolveCatalogName()
        {
            if (!string.IsNullOrWhiteSpace(catalogName))
                return catalogName.Trim();

            string modelName = modelInfo?.getoName();
            return string.IsNullOrWhiteSpace(modelName) ? string.Empty : modelName.Trim();
        }

        private string ResolveCatalogLongId(VersionOption sourceVersion)
        {
            if (!string.IsNullOrWhiteSpace(catalogLongId))
                return catalogLongId.Trim();

            if (!string.IsNullOrWhiteSpace(sourceVersion?.ModelLongId))
                return sourceVersion.ModelLongId.Trim();

            string locator = modelInfo?.getoLocation();
            string modelLongId = ExtractQueryValue(locator, "modelLongId");
            return string.IsNullOrWhiteSpace(modelLongId) ? string.Empty : modelLongId.Trim();
        }

        private static List<VersionOption> LoadAvailableVersions(ModelInfo modelInfo)
        {
            var currentVersion = BuildCurrentVersionOption(modelInfo);

            if (!int.TryParse(currentVersion.VersionNo, out int latestVersion) || latestVersion < 1)
                return new List<VersionOption> { currentVersion };

            var versions = new List<VersionOption>();
            for (int version = latestVersion; version >= 1; version--)
            {
                versions.Add(new VersionOption(
                    BuildVersionDisplayName(modelInfo, version),
                    version.ToString(),
                    currentVersion.ModelLongId,
                    currentVersion.Locator));
            }

            return versions;
        }

        private static VersionOption BuildCurrentVersionOption(ModelInfo modelInfo)
        {
            string modelName = modelInfo?.getoName();
            string locator = modelInfo?.getoLocation();
            string versionNo = ExtractQueryValue(locator, "version");
            string modelLongId = ExtractQueryValue(locator, "modelLongId");

            string displayName = string.IsNullOrWhiteSpace(versionNo)
                ? "Gecerli Versiyon"
                : "Versiyon " + versionNo;

            if (!string.IsNullOrWhiteSpace(modelName))
                displayName += " - " + modelName;

            return new VersionOption(displayName, versionNo, modelLongId, locator);
        }

        private static string BuildVersionDisplayName(ModelInfo modelInfo, int version)
        {
            string modelName = modelInfo?.getoName();
            string displayName = "Versiyon " + version;

            if (!string.IsNullOrWhiteSpace(modelName))
                displayName += " - " + modelName;

            return displayName;
        }

        private static string ExtractQueryValue(string value, string key)
        {
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(key))
                return string.Empty;

            var match = Regex.Match(
                value,
                @"(?:\?|&)" + Regex.Escape(key) + @"=([^&\s\)]+)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            return match.Success ? Uri.UnescapeDataString(match.Groups[1].Value) : string.Empty;
        }

        private sealed class VersionOption
        {
            public VersionOption(string displayName, string versionNo, string modelLongId, string locator)
            {
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Versiyon" : displayName;
                VersionNo = versionNo ?? string.Empty;
                ModelLongId = modelLongId ?? string.Empty;
                Locator = locator ?? string.Empty;
            }

            public string DisplayName { get; }

            public string VersionNo { get; }

            public string ModelLongId { get; }

            public string Locator { get; }
        }
    }
}
