using MelonLoader;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using System.Linq;
using TMPro;

[assembly: MelonInfo(typeof(CoffeeTalkBlindAccess.BlindAccessMod), "Coffee Talk Blind Access", "2.5.0", "YourName")]
[assembly: MelonGame("Toge Productions", "CoffeeTalk")]

namespace CoffeeTalkBlindAccess
{
    public class BlindAccessMod : MelonMod
    {
        private List<Selectable> currentSelectables = new List<Selectable>();
        private int currentIndex = 0;
        private string lastCopiedText = "";
        private string lastDialogueText = "";
        private bool latteArtDetected = false;
        private string lastSeenDialogue = "";
        private float dialogueStableTime = 0f;

        private bool inStoryMode = false;
        private bool inBrewingMode = false;
        private int lastButtonCount = 0;
        
        private bool isSelectingIngredients = false;
        private float lastIngredientSelectTime = 0f;
        private int ingredientCount = 0;
        
        // NEW: Track if we're in smartphone mode
        private bool inSmartphoneMode = false;

        public override void OnUpdate()
        {
            CheckForLatteArt();
            CheckBrewingMode();
            CheckSmartphoneMode();
            AutoDetectMode();

            if (Input.GetKeyDown(KeyCode.M))
            {
                ToggleMode();
            }

            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.RightArrow))
            {
                if (inStoryMode && !inSmartphoneMode)
                {
                    AdvanceDialogue();
                }
                else
                {
                    NavigateNext();
                }
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                if (!inStoryMode || inSmartphoneMode)
                {
                    NavigatePrevious();
                }
            }

            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (inStoryMode && !inSmartphoneMode)
                {
                    AdvanceDialogue();
                    // FIXED: Also try simulating a screen click for games that need it
                    SimulateScreenClick();
                }
                else
                {
                    ActivateCurrent();
                }
            }

            if (Input.GetKeyDown(KeyCode.L))
            {
                LogAllVisibleText();
            }

            if (Input.GetKeyDown(KeyCode.P))
            {
                AutoCompleteLatte();
            }

            if (Input.GetKeyDown(KeyCode.R))
            {
                ForceReadDialogue();
            }
            
            if (Input.GetKeyDown(KeyCode.D))
            {
                ReadAllCurrentDialogue();
            }

            // FIXED: Always try to auto-read dialogue in story mode, even if other flags are set
            if (inStoryMode)
            {
                CheckForNewDialogue();
            }
            
            // FIXED: Increased timeout to 10 seconds for ingredient selection
            if (isSelectingIngredients && Time.time - lastIngredientSelectTime > 10f)
            {
                isSelectingIngredients = false;
                ingredientCount = 0;
                Copy("Ingredient selection timeout - ready to brew");
            }
        }

        private void CheckSmartphoneMode()
        {
            // Check for smartphone/device UI elements
            var allObjects = GameObject.FindObjectsOfType<GameObject>()
                .Where(g => g != null && g.activeInHierarchy);

            bool smartphoneDetected = allObjects.Any(g =>
                g.name.ToLower().Contains("smartphone") ||
                g.name.ToLower().Contains("phone") ||
                g.name.ToLower().Contains("device") ||
                g.name.ToLower().Contains("tomodakill") ||
                g.name.ToLower().Contains("social"));

            // FIXED: Don't enter smartphone mode if we're in the middle of dialogue
            var dialogueText = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy &&
                       t.enabled && t.alpha > 0.5f && 
                       t.text.Length > 20 && !IsUIText(t.text))
                .FirstOrDefault();
            
            if (dialogueText != null && smartphoneDetected)
            {
                // There's dialogue visible, so stay in story mode
                smartphoneDetected = false;
            }

            if (smartphoneDetected && !inSmartphoneMode)
            {
                inSmartphoneMode = true;
                Copy("Smartphone mode - use arrows to navigate");
                RefreshSelectables();
            }
            else if (!smartphoneDetected && inSmartphoneMode)
            {
                inSmartphoneMode = false;
                Copy("Smartphone closed");
            }
        }

        private void AutoDetectMode()
        {
            if (inBrewingMode || isSelectingIngredients || inSmartphoneMode) return;
            
            int buttonCount = GameObject.FindObjectsOfType<Button>()
                .Count(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy);

            if (Mathf.Abs(buttonCount - lastButtonCount) > 5)
            {
                if (buttonCount > 8 && inStoryMode)
                {
                    inStoryMode = false;
                    Copy("Menu mode");
                    RefreshSelectables();
                }
                else if (buttonCount < 5 && !inStoryMode && !inBrewingMode)
                {
                    inStoryMode = true;
                    Copy("Story mode");
                }

                lastButtonCount = buttonCount;
            }
        }

        private void ToggleMode()
        {
            inStoryMode = !inStoryMode;

            if (inStoryMode)
            {
                Copy("Story mode");
                currentSelectables.Clear();
                currentIndex = 0;
            }
            else
            {
                Copy("Menu mode");
                RefreshSelectables();
                if (currentSelectables.Count > 0)
                {
                    currentIndex = 0;
                    SelectAndCopy(currentSelectables[currentIndex]);
                }
            }
        }

        private void CheckBrewingMode()
        {
            var brewButton = GameObject.FindObjectsOfType<Button>()
                .FirstOrDefault(b => b != null && b.gameObject != null &&
                               b.gameObject.activeInHierarchy &&
                               b.gameObject.name.ToLower().Contains("brew"));

            bool shouldBeInBrewingMode = brewButton != null;
            
            // FIXED: Don't enter brewing mode if we're in the middle of dialogue
            // Check if there's actual dialogue text visible
            var dialogueText = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy &&
                       t.enabled && t.alpha > 0.5f && 
                       t.text.Length > 20 && !IsUIText(t.text))
                .FirstOrDefault();
            
            if (dialogueText != null && shouldBeInBrewingMode)
            {
                // There's dialogue visible, so stay in story mode even if brew button exists
                shouldBeInBrewingMode = false;
            }

            if (shouldBeInBrewingMode && !inBrewingMode)
            {
                inBrewingMode = true;
                ingredientCount = 0;
                
                // CRITICAL FIX: Clear any EventSystem selection when entering brewing mode
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
                
                if (inStoryMode)
                {
                    inStoryMode = false;
                    Copy("Brewing mode - select ingredients then find brew button");
                    RefreshSelectables();
                }
            }
            else if (!shouldBeInBrewingMode && inBrewingMode)
            {
                inBrewingMode = false;
                inStoryMode = true;
                isSelectingIngredients = false;
                ingredientCount = 0;
            }
        }

        private void AdvanceDialogue()
        {
            // FIXED: Try to find and click dialogue boxes to progress
            var clickableDialogue = GameObject.FindObjectsOfType<Button>()
                .Where(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy)
                .FirstOrDefault(b => 
                {
                    string name = b.gameObject.name.ToLower();
                    return name.Contains("dialogue") || 
                           name.Contains("textbox") || 
                           name.Contains("message") ||
                           name.Contains("chatbox");
                });

            if (clickableDialogue != null)
            {
                clickableDialogue.onClick.Invoke();
                MelonLogger.Msg("Clicked dialogue box to progress");
            }
            else
            {
                // FIXED: Try clicking on the dialogue area itself
                var tmpTexts = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                    .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy &&
                           t.enabled &&
                           t.alpha > 0.5f &&
                           !string.IsNullOrWhiteSpace(t.text) &&
                           t.text.Length > 10)
                    .OrderByDescending(t => t.text.Length)
                    .ToList();

                if (tmpTexts.Count > 0)
                {
                    // Try to click the dialogue text's parent object
                    var mainDialogue = tmpTexts.FirstOrDefault(t => !IsUIText(t.text));
                    if (mainDialogue != null)
                    {
                        // Copy the text first
                        string text = CleanText(mainDialogue.text);
                        if (!string.IsNullOrEmpty(text) && text != lastDialogueText)
                        {
                            lastDialogueText = text;
                            lastSeenDialogue = "";
                            Copy(text);
                        }

                        // Try to find a button on the dialogue object or parent
                        var btn = mainDialogue.GetComponentInParent<Button>();
                        if (btn != null && btn.interactable)
                        {
                            btn.onClick.Invoke();
                            MelonLogger.Msg("Clicked dialogue text parent button");
                        }
                    }
                }
            }
        }

        private bool IsUIText(string text)
        {
            // FIXED: More specific filtering to avoid catching smartphone content
            string lower = text.ToLower();
            
            // Only filter out brewing UI elements, not general UI
            if (inBrewingMode)
            {
                return lower.Contains("primary") ||
                       lower.Contains("secondary") ||
                       lower.Contains("ingredient") ||
                       lower.Contains("base") ||
                       lower.Contains("warm") ||
                       lower.Contains("cool") ||
                       lower.Contains("sweet") ||
                       lower.Contains("bitter");
            }
            
            // Don't filter anything in smartphone mode
            if (inSmartphoneMode)
            {
                return false;
            }
            
            // In story mode, only filter very short UI elements
            return lower.Length < 3;
        }

        private void ActivateCurrent()
        {
            if (currentSelectables.Count == 0 || currentIndex < 0 || currentIndex >= currentSelectables.Count)
            {
                MelonLogger.Msg("ActivateCurrent: No valid selectable");
                return;
            }

            var cur = currentSelectables[currentIndex];
            if (cur == null || cur.gameObject == null)
            {
                RefreshSelectables();
                return;
            }

            if (cur is Button btn)
            {
                string btnText = GetTextFromGameObject(cur.gameObject);
                string btnName = btn.gameObject.name.ToLower();
                
                MelonLogger.Msg($"ActivateCurrent: Trying to activate {btnName}");
                
                // CRITICAL: Check if EventSystem has something else selected
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
                {
                    string selectedName = EventSystem.current.currentSelectedGameObject.name;
                    if (selectedName != btn.gameObject.name)
                    {
                        MelonLogger.Msg($"WARNING: EventSystem has {selectedName} selected but we're trying to activate {btnName}");
                        // Clear the EventSystem selection to be safe
                        EventSystem.current.SetSelectedGameObject(null);
                    }
                }
                
                // Check if this is an ingredient button (not BREW, RESET, SERVE, etc.)
                bool isIngredient = (btnName.Contains("coffee") || btnName.Contains("tea") || 
                                    btnName.Contains("milk") || btnName.Contains("cocoa") ||
                                    btnName.Contains("matcha") || btnName.Contains("honey") ||
                                    btnName.Contains("cinnamon") || btnName.Contains("cinamon") ||
                                    btnName.Contains("lemon") || btnName.Contains("mint") ||
                                    btnName.Contains("ginger")) &&
                                    btnName.Contains("button") &&
                                    !btnName.Contains("info") &&
                                    !btnName.Contains("brew") &&
                                    !btnName.Contains("reset");
                
                if (isIngredient && inBrewingMode)
                {
                    isSelectingIngredients = true;
                    lastIngredientSelectTime = Time.time;
                    ingredientCount++;
                    Copy($"{btnText} added (Ingredient {ingredientCount})");
                    
                    // CRITICAL FIX: Invoke the button click
                    btn.onClick.Invoke();
                    
                    // CRITICAL FIX: Clear EventSystem selection immediately after clicking ingredient
                    // This prevents the game from auto-selecting the brew button
                    if (EventSystem.current != null)
                    {
                        EventSystem.current.SetSelectedGameObject(null);
                    }
                    
                    // CRITICAL FIX: Refresh selectables list so we don't have stale references
                    MelonLoader.MelonCoroutines.Start(RefreshAfterDelay());
                    
                    return; // Exit early to prevent the invoke at the end
                }
                else if (btnName.Contains("brew") && inBrewingMode)
                {
                    Copy($"Brewing {ingredientCount} ingredients");
                    isSelectingIngredients = false;
                    ingredientCount = 0;
                }
                else
                {
                    Copy($"Activated: {btnText}");
                }
                
                btn.onClick.Invoke();
            }
        }

        private System.Collections.IEnumerator RefreshAfterDelay()
        {
            yield return new WaitForSeconds(0.1f);
            RefreshSelectables();
        }

        private void CheckForLatteArt()
        {
            var allObjects = GameObject.FindObjectsOfType<GameObject>()
                .Where(g => g != null && g.activeInHierarchy);

            bool inLatteArt = allObjects.Any(g =>
                g.name.ToLower().Contains("latte") ||
                g.name.ToLower().Contains("drawing") ||
                g.name.ToLower().Contains("minigame") ||
                g.name.ToLower().Contains("drawingtool"));

            if (inLatteArt && !latteArtDetected)
            {
                latteArtDetected = true;
                Copy("Latte art - auto-skipping");
                MelonLoader.MelonCoroutines.Start(SkipLatteArtDelayed());
            }
            else if (!inLatteArt)
            {
                latteArtDetected = false;
            }
        }

        private System.Collections.IEnumerator SkipLatteArtDelayed()
        {
            yield return new WaitForSeconds(1f);

            var buttons = GameObject.FindObjectsOfType<Button>()
                .Where(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy);

            foreach (var btn in buttons)
            {
                string btnName = btn.gameObject.name.ToLower();
                if (btnName.Contains("skip") ||
                    btnName.Contains("done") ||
                    btnName.Contains("complete") ||
                    btnName.Contains("finish"))
                {
                    btn.onClick.Invoke();
                    break;
                }
            }
        }

        private void NavigateNext()
        {
            // FIXED: Always refresh when not selecting ingredients to avoid stale UI
            if (!isSelectingIngredients)
            {
                RefreshSelectables();
            }
            
            if (currentSelectables.Count == 0) return;

            currentIndex = (currentIndex + 1) % currentSelectables.Count;
            
            // CRITICAL FIX: Never use EventSystem selection during brewing to prevent auto-focus
            if (isSelectingIngredients || inBrewingMode)
            {
                CopyOnly(currentSelectables[currentIndex]);
            }
            else
            {
                SelectAndCopy(currentSelectables[currentIndex]);
            }
        }

        private void NavigatePrevious()
        {
            // FIXED: Always refresh when not selecting ingredients
            if (!isSelectingIngredients)
            {
                RefreshSelectables();
            }
            
            if (currentSelectables.Count == 0) return;

            currentIndex--;
            if (currentIndex < 0) currentIndex = currentSelectables.Count - 1;
            
            // CRITICAL FIX: Never use EventSystem selection during brewing
            if (isSelectingIngredients || inBrewingMode)
            {
                CopyOnly(currentSelectables[currentIndex]);
            }
            else
            {
                SelectAndCopy(currentSelectables[currentIndex]);
            }
        }

        private void RefreshSelectables()
        {
            currentSelectables.Clear();

            var buttons = GameObject.FindObjectsOfType<Button>()
                .Where(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy && b.interactable)
                .Select(b => b as Selectable);

            var toggles = GameObject.FindObjectsOfType<Toggle>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy && t.interactable)
                .Select(t => t as Selectable);

            currentSelectables.AddRange(buttons);
            currentSelectables.AddRange(toggles);

            currentSelectables = currentSelectables
                .Where(s => s != null && s.transform != null)
                .OrderBy(s => -s.transform.position.y)
                .ThenBy(s => s.transform.position.x)
                .ToList();

            if (currentIndex >= currentSelectables.Count)
            {
                currentIndex = 0;
            }
        }

        private void SelectAndCopy(Selectable selectable)
        {
            if (selectable == null || selectable.gameObject == null) return;

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(selectable.gameObject);
            }

            string textToCopy = GetTextFromGameObject(selectable.gameObject);

            if (!string.IsNullOrEmpty(textToCopy) && textToCopy != lastCopiedText)
            {
                Copy(textToCopy);
            }
        }

        // Copy text without selecting the button in EventSystem
        // CRITICAL: This prevents the game from auto-focusing the brew button
        private void CopyOnly(Selectable selectable)
        {
            if (selectable == null || selectable.gameObject == null) return;

            string textToCopy = GetTextFromGameObject(selectable.gameObject);

            if (!string.IsNullOrEmpty(textToCopy) && textToCopy != lastCopiedText)
            {
                Copy(textToCopy);
            }
        }

        private void CheckForNewDialogue()
        {
            var tmpTexts = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy &&
                       t.enabled &&
                       t.alpha > 0.5f &&
                       !string.IsNullOrWhiteSpace(t.text))
                .ToList();

            if (tmpTexts.Count == 0) return;

            // FIXED: Get ALL dialogue, not just the longest one
            var allDialogue = tmpTexts
                .Where(t => t.text.Length > 3 && !IsUIText(t.text))
                .OrderByDescending(t => t.text.Length)
                .ToList();

            if (allDialogue.Count == 0) return;

            // Check the longest dialogue text
            var mainDialogue = allDialogue[0];
            string currentDialogue = CleanText(mainDialogue.text);

            if (currentDialogue != lastSeenDialogue)
            {
                lastSeenDialogue = currentDialogue;
                dialogueStableTime = Time.time;
            }
            else
            {
                if (!string.IsNullOrEmpty(currentDialogue) &&
                    currentDialogue != lastDialogueText &&
                    currentDialogue != lastCopiedText &&
                    currentDialogue.Length > 3 &&
                    Time.time - dialogueStableTime > 0.3f) // FIXED: Reduced delay from 0.5 to 0.3
                {
                    lastDialogueText = currentDialogue;
                    
                    // FIXED: Also check for character names and combine them
                    string fullText = currentDialogue;
                    
                    // Look for character name text (usually shorter text above dialogue)
                    var nameText = tmpTexts
                        .Where(t => t.text.Length > 0 && 
                               t.text.Length < 20 && 
                               !IsUIText(t.text) &&
                               t.text != currentDialogue &&
                               char.IsUpper(t.text[0]))
                        .OrderBy(t => t.transform.position.y) // Names are usually above dialogue
                        .FirstOrDefault();
                    
                    if (nameText != null && !currentDialogue.Contains(nameText.text))
                    {
                        fullText = CleanText(nameText.text) + ": " + currentDialogue;
                    }
                    
                    Copy(fullText);
                }
            }
        }

        private void ForceReadDialogue()
        {
            var tmpTexts = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy &&
                       t.enabled &&
                       t.alpha > 0.5f &&
                       !string.IsNullOrWhiteSpace(t.text) &&
                       t.text.Length > 3)
                .OrderByDescending(t => t.text.Length)
                .ToList();

            MelonLogger.Msg($"ForceRead found {tmpTexts.Count} text objects");

            if (tmpTexts.Count > 0)
            {
                for (int i = 0; i < Mathf.Min(3, tmpTexts.Count); i++)
                {
                    string text = CleanText(tmpTexts[i].text);
                    if (!IsUIText(text))
                    {
                        Copy(text);
                        lastDialogueText = text;
                        lastSeenDialogue = "";
                        MelonLogger.Msg($"ForceRead copied: {text}");
                        return;
                    }
                }
            }
        }

        private void ReadAllCurrentDialogue()
        {
            var tmpTexts = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy &&
                       t.enabled &&
                       t.alpha > 0.5f &&
                       !string.IsNullOrWhiteSpace(t.text))
                .OrderByDescending(t => t.text.Length)
                .ToList();

            MelonLogger.Msg($"ReadAll found {tmpTexts.Count} text objects");

            List<string> allText = new List<string>();
            
            foreach (var t in tmpTexts)
            {
                string text = CleanText(t.text);
                if (!string.IsNullOrEmpty(text) && text.Length > 2)
                {
                    allText.Add(text);
                }
            }

            if (allText.Count > 0)
            {
                string combined = string.Join(" | ", allText);
                Copy(combined);
                MelonLogger.Msg($"ReadAll copied {allText.Count} text elements");
            }
            else
            {
                Copy("No readable text found");
            }
        }

        private void SimulateScreenClick()
        {
            // NEW: First try to find clickable UI elements that aren't buttons
            var clickableImages = GameObject.FindObjectsOfType<UnityEngine.UI.Image>()
                .Where(img => img != null && img.gameObject != null && img.gameObject.activeInHierarchy)
                .ToList();

            foreach (var img in clickableImages)
            {
                string name = img.gameObject.name.ToLower();
                
                // Look for dialogue-related clickable images
                if (name.Contains("dialogue") || name.Contains("textbox") || 
                    name.Contains("dialog") || name.Contains("chat") ||
                    name.Contains("message") || name.Contains("panel"))
                {
                    var btn = img.GetComponent<Button>();
                    if (btn != null && btn.interactable)
                    {
                        btn.onClick.Invoke();
                        MelonLogger.Msg($"Clicked image button {img.gameObject.name}");
                        return;
                    }
                }
            }
            
            // Look for regular buttons that might advance dialogue
            var allButtons = GameObject.FindObjectsOfType<Button>()
                .Where(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy && b.interactable)
                .ToList();

            // Try to find a button that might be a dialogue advancer
            foreach (var btn in allButtons)
            {
                string name = btn.gameObject.name.ToLower();
                
                // Common names for dialogue advance buttons
                if (name.Contains("dialogueclick") || 
                    name.Contains("dialogue") ||
                    name.Contains("clickarea") ||
                    name.Contains("advance") ||
                    name.Contains("continue") ||
                    name.Contains("next") ||
                    name.Contains("auto") ||
                    name.Contains("screen") ||
                    name.Contains("backdrop") ||
                    name.Contains("background"))
                {
                    btn.onClick.Invoke();
                    MelonLogger.Msg($"Clicked {btn.gameObject.name} to advance dialogue");
                    return;
                }
            }

            // If no specific button found, try clicking the first large button/image
            var largeButtons = allButtons
                .Where(b => 
                {
                    var rect = b.GetComponent<RectTransform>();
                    return rect != null && rect.sizeDelta.x > 500 && rect.sizeDelta.y > 300;
                })
                .ToList();

            if (largeButtons.Count > 0)
            {
                largeButtons[0].onClick.Invoke();
                MelonLogger.Msg($"Clicked large button {largeButtons[0].gameObject.name}");
                return;
            }
            
            // Last resort: look for ANY clickable area covering most of the screen
            var largeImages = clickableImages
                .Where(img =>
                {
                    var rect = img.GetComponent<RectTransform>();
                    if (rect != null && rect.sizeDelta.x > 800 && rect.sizeDelta.y > 400)
                    {
                        var btn = img.GetComponent<Button>();
                        return btn != null && btn.interactable;
                    }
                    return false;
                })
                .ToList();
                
            if (largeImages.Count > 0)
            {
                var btn = largeImages[0].GetComponent<Button>();
                if (btn != null)
                {
                    btn.onClick.Invoke();
                    MelonLogger.Msg($"Clicked large image {largeImages[0].gameObject.name}");
                }
            }
        }

        private void LogAllVisibleText()
        {
            MelonLogger.Msg("=== DEBUG ===");
            MelonLogger.Msg($"Mode: {(inStoryMode ? "STORY" : "MENU")} | Brewing: {inBrewingMode} | Selecting: {isSelectingIngredients} | Ingredients: {ingredientCount} | Smartphone: {inSmartphoneMode}");
            MelonLogger.Msg($"Buttons: {currentSelectables.Count}");

            var tmpTexts = GameObject.FindObjectsOfType<TextMeshProUGUI>()
                .Where(t => t != null && t.gameObject != null && t.gameObject.activeInHierarchy && t.enabled)
                .ToList();

            MelonLogger.Msg($"=== ALL TEXT ({tmpTexts.Count} objects) ===");
            foreach (var t in tmpTexts)
            {
                MelonLogger.Msg($"TMP [{t.gameObject.name}] Alpha:{t.alpha} Text: {t.text}");
            }

            var buttons = GameObject.FindObjectsOfType<Button>()
                .Where(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy)
                .ToList();

            MelonLogger.Msg($"=== ALL BUTTONS ({buttons.Count} objects) ===");
            foreach (var b in buttons)
            {
                var btnText = GetTextFromGameObject(b.gameObject);
                MelonLogger.Msg($"Button: {b.gameObject.name} - Interactable:{b.interactable} - Text:{btnText}");
            }
            
            // NEW: Log ALL gameobjects that might be ingredient buttons
            var allObjects = GameObject.FindObjectsOfType<GameObject>()
                .Where(g => g != null && g.activeInHierarchy)
                .ToList();
            
            MelonLogger.Msg($"=== POTENTIAL INGREDIENT OBJECTS ===");
            foreach (var obj in allObjects)
            {
                string name = obj.name.ToLower();
                if (name.Contains("coffee") || name.Contains("tea") || name.Contains("milk") ||
                    name.Contains("ginger") || name.Contains("mint") || name.Contains("lemon") ||
                    name.Contains("honey") || name.Contains("cinnamon") || name.Contains("matcha") ||
                    name.Contains("cocoa") || name.Contains("ingredient"))
                {
                    var hasButton = obj.GetComponent<Button>() != null;
                    var hasImage = obj.GetComponent<UnityEngine.UI.Image>() != null;
                    var hasEventTrigger = obj.GetComponent<EventTrigger>() != null;
                    MelonLogger.Msg($"INGREDIENT OBJ: {obj.name} - Button:{hasButton} - Image:{hasImage} - EventTrigger:{hasEventTrigger} - Active:{obj.activeInHierarchy}");
                }
            }

            MelonLogger.Msg("=== END ===");
        }

        private void AutoCompleteLatte()
        {
            var buttons = GameObject.FindObjectsOfType<Button>()
                .Where(b => b != null && b.gameObject != null && b.gameObject.activeInHierarchy);

            foreach (var btn in buttons)
            {
                string btnName = btn.gameObject.name.ToLower();
                if (btnName.Contains("complete") ||
                    btnName.Contains("skip") ||
                    btnName.Contains("done") ||
                    btnName.Contains("finish"))
                {
                    btn.onClick.Invoke();
                    Copy("Latte skipped");
                    return;
                }
            }

            Copy("No skip button - press L for debug");
        }

        private string GetTextFromGameObject(GameObject obj)
        {
            if (obj == null) return "";

            var allChildText = new List<string>();

            var tmpTexts = obj.GetComponentsInChildren<TextMeshProUGUI>();
            foreach (var tmp in tmpTexts)
            {
                if (tmp != null && !string.IsNullOrEmpty(tmp.text))
                {
                    allChildText.Add(CleanText(tmp.text));
                }
            }

            var regularTexts = obj.GetComponentsInChildren<Text>();
            foreach (var txt in regularTexts)
            {
                if (txt != null && !string.IsNullOrEmpty(txt.text))
                {
                    allChildText.Add(CleanText(txt.text));
                }
            }

            if (allChildText.Count > 1)
            {
                return string.Join(" ", allChildText);
            }
            else if (allChildText.Count == 1)
            {
                return allChildText[0];
            }

            return CleanText(obj.name);
        }

        private string CleanText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = System.Text.RegularExpressions.Regex.Replace(text, "<.*?>", "");
            return text.Trim();
        }

        private void Copy(string text)
        {
            if (string.IsNullOrEmpty(text) || text == lastCopiedText) return;
            lastCopiedText = text;
            GUIUtility.systemCopyBuffer = text;
            MelonLogger.Msg($"Copied: {text}");
        }
    }
}
