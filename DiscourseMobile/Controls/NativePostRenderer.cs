using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using DiscourseMobile.Services;
using Windows.System;
using Windows.UI;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Documents;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace DiscourseMobile.Controls
{
    /// <summary>
    /// Pure native UWP XAML renderer for Discourse cooked HTML (compatible with W10M 14393+).
    /// Completely bypasses EdgeHTML CSS bugs and loads all images via DiscourseHttpClient.
    /// </summary>
    public static class NativePostRenderer
    {
        private static readonly HashSet<string> VoidTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"
        };

        private static readonly HashSet<string> BlockTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "p", "div", "blockquote", "aside", "pre", "ul", "ol", "li", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "details", "table", "tr", "figure"
        };

        private class HtmlNode
        {
            public bool IsText;
            public string Text;
            public string Tag;
            public Dictionary<string, string> Attrs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public List<HtmlNode> Children = new List<HtmlNode>();

            public string GetAttr(string name)
            {
                string val;
                return Attrs.TryGetValue(name, out val) ? val : "";
            }

            public bool HasClass(string className)
            {
                string cls = GetAttr("class");
                if (string.IsNullOrEmpty(cls)) return false;
                string[] parts = cls.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (string.Equals(parts[i], className, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        private class RenderContext
        {
            public ImageLoaderService ImageLoader;
            public DiscourseHttpClient HttpClient;
            public double BaseFontSize;
            public bool AutoLoadImages;
            public Action<string> OnImageClicked;
            public Action<int> OnInternalTopicClicked;
        }

        public static UIElement RenderCookedHtml(
            string html,
            ImageLoaderService imageLoader,
            DiscourseHttpClient httpClient,
            double baseFontSize,
            bool autoLoadImages,
            Action<string> onImageClicked,
            Action<int> onInternalTopicClicked)
        {
            var rootPanel = new StackPanel();
            if (string.IsNullOrWhiteSpace(html))
            {
                return rootPanel;
            }

            var ctx = new RenderContext
            {
                ImageLoader = imageLoader,
                HttpClient = httpClient,
                BaseFontSize = baseFontSize > 10 ? baseFontSize : 15.0,
                AutoLoadImages = autoLoadImages,
                OnImageClicked = onImageClicked,
                OnInternalTopicClicked = onInternalTopicClicked
            };

            HtmlNode doc = ParseHtml(html);
            RenderChildrenIntoPanel(doc.Children, rootPanel, ctx, false);
            return rootPanel;
        }

        private static void RenderChildrenIntoPanel(List<HtmlNode> nodes, StackPanel panel, RenderContext ctx, bool insideQuote)
        {
            Paragraph currentPara = null;
            RichTextBlock currentRtb = null;

            Action flushParagraph = () =>
            {
                if (currentPara != null && currentPara.Inlines.Count > 0)
                {
                    currentRtb = new RichTextBlock
                    {
                        FontSize = ctx.BaseFontSize,
                        Foreground = new SolidColorBrush(insideQuote ? Color.FromArgb(255, 200, 200, 200) : Color.FromArgb(255, 238, 238, 238)),
                        TextWrapping = TextWrapping.Wrap,
                        IsTextSelectionEnabled = true,
                        Margin = new Thickness(0, 0, 0, 8)
                    };
                    currentRtb.Blocks.Add(currentPara);
                    panel.Children.Add(currentRtb);
                }
                currentPara = null;
                currentRtb = null;
            };

            for (int i = 0; i < nodes.Count; i++)
            {
                HtmlNode node = nodes[i];
                if (node.IsText)
                {
                    string decoded = CleanInlineText(node.Text);
                    if (!string.IsNullOrEmpty(decoded))
                    {
                        if (currentPara == null) currentPara = new Paragraph();
                        currentPara.Inlines.Add(new Run { Text = decoded });
                    }
                    continue;
                }

                string tag = node.Tag;

                // Skip Discourse lightbox metadata footer or hidden SVG icons
                if (tag == "svg" || tag == "script" || tag == "style" ||
                    node.HasClass("meta") || node.HasClass("d-icon") || node.HasClass("quote-controls"))
                {
                    continue;
                }

                // Standalone image or lightbox wrapper
                if (tag == "img" && !node.HasClass("emoji") && !node.HasClass("avatar"))
                {
                    flushParagraph();
                    AddImageElement(node, panel, ctx, null);
                    continue;
                }

                if (tag == "a" && node.HasClass("lightbox"))
                {
                    flushParagraph();
                    string fullHref = node.GetAttr("href");
                    HtmlNode imgChild = FindFirstTag(node, "img");
                    if (imgChild != null)
                    {
                        AddImageElement(imgChild, panel, ctx, fullHref);
                    }
                    else if (!string.IsNullOrEmpty(fullHref))
                    {
                        AddLinkCard(fullHref, ExtractPlainText(node), panel, ctx);
                    }
                    continue;
                }

                if (tag == "div" && node.HasClass("lightbox-wrapper"))
                {
                    flushParagraph();
                    HtmlNode aLightbox = FindFirstTag(node, "a");
                    HtmlNode imgChild = FindFirstTag(node, "img");
                    string fullHref = aLightbox != null ? aLightbox.GetAttr("href") : null;
                    if (imgChild != null)
                    {
                        AddImageElement(imgChild, panel, ctx, fullHref);
                    }
                    continue;
                }

                if (tag == "pre")
                {
                    flushParagraph();
                    string codeText = WebUtility.HtmlDecode(ExtractRawText(node)).Trim('\r', '\n');
                    panel.Children.Add(BuildCodeBlock(codeText, ctx));
                    continue;
                }

                if (tag == "blockquote" || (tag == "aside" && (node.HasClass("quote") || node.HasClass("onebox"))))
                {
                    flushParagraph();
                    panel.Children.Add(BuildQuoteOrOnebox(node, ctx));
                    continue;
                }

                if (tag == "details")
                {
                    flushParagraph();
                    panel.Children.Add(BuildDetailsExpander(node, ctx));
                    continue;
                }

                if (tag == "hr")
                {
                    flushParagraph();
                    panel.Children.Add(new Border
                    {
                        Height = 1,
                        Background = new SolidColorBrush(Color.FromArgb(255, 55, 55, 55)),
                        Margin = new Thickness(0, 8, 0, 10)
                    });
                    continue;
                }

                if (tag == "h1" || tag == "h2" || tag == "h3" || tag == "h4" || tag == "h5" || tag == "h6")
                {
                    flushParagraph();
                    double hSize = ctx.BaseFontSize + (tag == "h1" ? 6 : tag == "h2" ? 4 : tag == "h3" ? 2 : 1);
                    var tb = new TextBlock
                    {
                        Text = CleanInlineText(ExtractPlainText(node)).Trim(),
                        FontSize = hSize,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Colors.White),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 6, 0, 6)
                    };
                    if (!string.IsNullOrEmpty(tb.Text))
                    {
                        panel.Children.Add(tb);
                    }
                    continue;
                }

                if (tag == "ul" || tag == "ol")
                {
                    flushParagraph();
                    RenderList(node, tag == "ol", panel, ctx, insideQuote);
                    continue;
                }

                if (tag == "table")
                {
                    flushParagraph();
                    RenderTableFallback(node, panel, ctx);
                    continue;
                }

                if (tag == "p" || tag == "div" || tag == "section" || tag == "article" || tag == "figure" || tag == "header")
                {
                    flushParagraph();
                    // Check if paragraph contains block-level images or child blocks
                    if (ContainsBlockOrLargeImage(node))
                    {
                        RenderChildrenIntoPanel(node.Children, panel, ctx, insideQuote);
                    }
                    else
                    {
                        var p = new Paragraph();
                        AppendInlines(node.Children, p.Inlines, ctx, false, false, false);
                        if (p.Inlines.Count > 0)
                        {
                            var rtb = new RichTextBlock
                            {
                                FontSize = ctx.BaseFontSize,
                                Foreground = new SolidColorBrush(insideQuote ? Color.FromArgb(255, 200, 200, 200) : Color.FromArgb(255, 238, 238, 238)),
                                TextWrapping = TextWrapping.Wrap,
                                IsTextSelectionEnabled = true,
                                Margin = new Thickness(0, 0, 0, 8)
                            };
                            rtb.Blocks.Add(p);
                            panel.Children.Add(rtb);
                        }
                    }
                    continue;
                }

                // Inline element at top level
                if (currentPara == null) currentPara = new Paragraph();
                AppendSingleInline(node, currentPara.Inlines, ctx, false, false, false);
            }

            flushParagraph();
        }

        private static void AppendInlines(List<HtmlNode> nodes, InlineCollection target, RenderContext ctx, bool bold, bool italic, bool code)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                AppendSingleInline(nodes[i], target, ctx, bold, italic, code);
            }
        }

        private static void AppendSingleInline(HtmlNode node, InlineCollection target, RenderContext ctx, bool bold, bool italic, bool code)
        {
            if (node.IsText)
            {
                string text = CleanInlineText(node.Text);
                if (!string.IsNullOrEmpty(text))
                {
                    var run = new Run { Text = text };
                    if (bold) run.FontWeight = FontWeights.SemiBold;
                    if (italic) run.FontStyle = FontStyle.Italic;
                    if (code)
                    {
                        run.FontFamily = new FontFamily("Consolas");
                        run.Foreground = new SolidColorBrush(Color.FromArgb(255, 130, 210, 255));
                    }
                    target.Add(run);
                }
                return;
            }

            string tag = node.Tag;
            if (tag == "br")
            {
                target.Add(new LineBreak());
                return;
            }

            if (tag == "img")
            {
                if (node.HasClass("emoji"))
                {
                    string alt = node.GetAttr("alt");
                    if (string.IsNullOrEmpty(alt)) alt = node.GetAttr("title");
                    if (!string.IsNullOrEmpty(alt))
                    {
                        target.Add(new Run { Text = alt });
                    }
                }
                else if (!node.HasClass("avatar"))
                {
                    string src = node.GetAttr("src");
                    if (!string.IsNullOrEmpty(src))
                    {
                        var link = CreateHyperlink("[查看图片]", src, ctx, true);
                        target.Add(link);
                    }
                }
                return;
            }

            if (tag == "a")
            {
                string href = node.GetAttr("href");
                string label = CleanInlineText(ExtractPlainText(node)).Trim();
                if (string.IsNullOrEmpty(label))
                {
                    label = href;
                }
                if (!string.IsNullOrEmpty(href))
                {
                    target.Add(CreateHyperlink(label, href, ctx, false));
                }
                else if (!string.IsNullOrEmpty(label))
                {
                    target.Add(new Run { Text = label });
                }
                return;
            }

            if (tag == "strong" || tag == "b")
            {
                AppendInlines(node.Children, target, ctx, true, italic, code);
                return;
            }

            if (tag == "em" || tag == "i")
            {
                AppendInlines(node.Children, target, ctx, bold, true, code);
                return;
            }

            if (tag == "code" || tag == "kbd")
            {
                AppendInlines(node.Children, target, ctx, bold, italic, true);
                return;
            }

            if (tag == "del" || tag == "s")
            {
                string strikeText = CleanInlineText(ExtractPlainText(node));
                if (!string.IsNullOrEmpty(strikeText))
                {
                    target.Add(new Run
                    {
                        Text = strikeText,
                        Foreground = new SolidColorBrush(Color.FromArgb(255, 130, 130, 130))
                    });
                }
                return;
            }

            AppendInlines(node.Children, target, ctx, bold, italic, code);
        }

        private static Hyperlink CreateHyperlink(string label, string href, RenderContext ctx, bool isImageLink)
        {
            var link = new Hyperlink
            {
                Foreground = new SolidColorBrush(Color.FromArgb(255, 76, 175, 255))
            };
            link.Inlines.Add(new Run { Text = label });

            string resolved = ctx.HttpClient != null ? ctx.HttpClient.ResolveUrl(href) : href;
            link.Click += async (s, e) =>
            {
                if (isImageLink && ctx.OnImageClicked != null)
                {
                    ctx.OnImageClicked(resolved);
                    return;
                }

                // Detect internal Discourse topic links (/t/slug/12345)
                if (ctx.OnInternalTopicClicked != null && ctx.HttpClient != null &&
                    resolved.StartsWith(ctx.HttpClient.Account.BaseUrl + "/t/", StringComparison.OrdinalIgnoreCase))
                {
                    Match m = Regex.Match(resolved, @"/t/(?:[^/]+/)?(\d+)");
                    int tid;
                    if (m.Success && int.TryParse(m.Groups[1].Value, out tid) && tid > 0)
                    {
                        ctx.OnInternalTopicClicked(tid);
                        return;
                    }
                }

                Uri uri;
                if (Uri.TryCreate(resolved, UriKind.Absolute, out uri))
                {
                    try
                    {
                        await Launcher.LaunchUriAsync(uri);
                    }
                    catch
                    {
                    }
                }
            };
            return link;
        }

        private static UIElement BuildCodeBlock(string codeText, RenderContext ctx)
        {
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 20, 22, 26)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 48, 52, 60)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 4, 0, 10)
            };

            var scroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollMode = ScrollMode.Auto,
                VerticalScrollMode = ScrollMode.Disabled
            };

            var tb = new TextBlock
            {
                Text = codeText,
                FontFamily = new FontFamily("Consolas"),
                FontSize = Math.Max(12, ctx.BaseFontSize - 2),
                Foreground = new SolidColorBrush(Color.FromArgb(255, 212, 226, 240)),
                IsTextSelectionEnabled = true
            };

            scroll.Content = tb;
            border.Child = scroll;
            return border;
        }

        private static UIElement BuildQuoteOrOnebox(HtmlNode node, RenderContext ctx)
        {
            bool isOnebox = node.HasClass("onebox");
            var border = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 22, 22, 24)),
                BorderBrush = new SolidColorBrush(isOnebox ? Color.FromArgb(255, 0, 150, 136) : Color.FromArgb(255, 0, 120, 215)),
                BorderThickness = new Thickness(3, 0, 0, 0),
                Padding = new Thickness(10, 6, 10, 4),
                Margin = new Thickness(0, 4, 0, 10)
            };

            var inner = new StackPanel();
            string quoteUser = node.GetAttr("data-username");
            if (!string.IsNullOrEmpty(quoteUser))
            {
                inner.Children.Add(new TextBlock
                {
                    Text = "引用 @" + quoteUser + "：",
                    FontSize = Math.Max(12, ctx.BaseFontSize - 2),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 130, 190, 255)),
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }

            RenderChildrenIntoPanel(node.Children, inner, ctx, true);
            border.Child = inner;
            return border;
        }

        private static UIElement BuildDetailsExpander(HtmlNode node, RenderContext ctx)
        {
            string summaryText = "展开折叠内容";
            var bodyNodes = new List<HtmlNode>();

            for (int i = 0; i < node.Children.Count; i++)
            {
                HtmlNode child = node.Children[i];
                if (!child.IsText && child.Tag == "summary")
                {
                    string s = CleanInlineText(ExtractPlainText(child)).Trim();
                    if (!string.IsNullOrEmpty(s)) summaryText = s;
                }
                else
                {
                    bodyNodes.Add(child);
                }
            }

            var container = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 20, 20, 22)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 55, 55, 60)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(8),
                Margin = new Thickness(0, 4, 0, 10)
            };

            var stack = new StackPanel();
            var toggleBtn = new Button
            {
                Content = "▸ " + summaryText,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Colors.Transparent),
                Foreground = new SolidColorBrush(Color.FromArgb(255, 120, 195, 255)),
                Padding = new Thickness(4, 2, 4, 2)
            };

            var contentPanel = new StackPanel
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(4, 6, 0, 0)
            };
            bool rendered = false;

            toggleBtn.Click += (s, e) =>
            {
                if (contentPanel.Visibility == Visibility.Collapsed)
                {
                    if (!rendered)
                    {
                        RenderChildrenIntoPanel(bodyNodes, contentPanel, ctx, false);
                        rendered = true;
                    }
                    contentPanel.Visibility = Visibility.Visible;
                    toggleBtn.Content = "▾ " + summaryText;
                }
                else
                {
                    contentPanel.Visibility = Visibility.Collapsed;
                    toggleBtn.Content = "▸ " + summaryText;
                }
            };

            stack.Children.Add(toggleBtn);
            stack.Children.Add(contentPanel);
            container.Child = stack;
            return container;
        }

        private static void RenderList(HtmlNode listNode, bool ordered, StackPanel panel, RenderContext ctx, bool insideQuote)
        {
            int index = 1;
            for (int i = 0; i < listNode.Children.Count; i++)
            {
                HtmlNode li = listNode.Children[i];
                if (li.IsText || li.Tag != "li") continue;

                var row = new Grid { Margin = new Thickness(6, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var bullet = new TextBlock
                {
                    Text = ordered ? (index + ". ") : "• ",
                    FontSize = ctx.BaseFontSize,
                    Foreground = new SolidColorBrush(Color.FromArgb(255, 150, 150, 150)),
                    Margin = new Thickness(0, 0, 4, 0)
                };
                Grid.SetColumn(bullet, 0);

                var itemPanel = new StackPanel();
                RenderChildrenIntoPanel(li.Children, itemPanel, ctx, insideQuote);
                Grid.SetColumn(itemPanel, 1);

                row.Children.Add(bullet);
                row.Children.Add(itemPanel);
                panel.Children.Add(row);
                index++;
            }
        }

        private static void RenderTableFallback(HtmlNode tableNode, StackPanel panel, RenderContext ctx)
        {
            var sb = new StringBuilder();
            CollectTableRows(tableNode, sb);
            string text = sb.ToString().Trim();
            if (!string.IsNullOrEmpty(text))
            {
                panel.Children.Add(BuildCodeBlock(text, ctx));
            }
        }

        private static void CollectTableRows(HtmlNode node, StringBuilder sb)
        {
            if (node.IsText) return;
            if (node.Tag == "tr")
            {
                var cells = new List<string>();
                for (int i = 0; i < node.Children.Count; i++)
                {
                    HtmlNode c = node.Children[i];
                    if (!c.IsText && (c.Tag == "td" || c.Tag == "th"))
                    {
                        cells.Add(CleanInlineText(ExtractPlainText(c)).Trim());
                    }
                }
                if (cells.Count > 0)
                {
                    sb.AppendLine(string.Join(" | ", cells));
                }
                return;
            }
            for (int i = 0; i < node.Children.Count; i++)
            {
                CollectTableRows(node.Children[i], sb);
            }
        }

        private static void AddImageElement(HtmlNode imgNode, StackPanel panel, RenderContext ctx, string fullHrefOverride)
        {
            string src = imgNode.GetAttr("src");
            if (string.IsNullOrEmpty(src)) src = imgNode.GetAttr("data-small-upload");
            if (string.IsNullOrEmpty(src)) return;

            string resolvedThumb = ctx.HttpClient != null ? ctx.HttpClient.ResolveUrl(src) : src;
            string resolvedFull = !string.IsNullOrEmpty(fullHrefOverride) && ctx.HttpClient != null
                ? ctx.HttpClient.ResolveUrl(fullHrefOverride)
                : resolvedThumb;

            var container = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(255, 20, 20, 20)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(255, 45, 45, 45)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 4, 0, 10),
                HorizontalAlignment = HorizontalAlignment.Left
            };

            var stack = new StackPanel();
            var statusText = new TextBlock
            {
                Text = ctx.AutoLoadImages ? "正在加载图片..." : "点击加载图片",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromArgb(255, 150, 150, 150)),
                Margin = new Thickness(10, 8, 10, 8)
            };

            var img = new Image
            {
                Stretch = Stretch.Uniform,
                MaxHeight = 380,
                Visibility = Visibility.Collapsed
            };

            stack.Children.Add(statusText);
            stack.Children.Add(img);
            container.Child = stack;

            bool loaded = false;
            Func<System.Threading.Tasks.Task> doLoad = async () =>
            {
                if (loaded || ctx.ImageLoader == null) return;
                statusText.Text = "正在加载图片...";
                BitmapImage bmp = await ctx.ImageLoader.LoadBitmapAsync(resolvedThumb, 800);
                if (bmp != null)
                {
                    img.Source = bmp;
                    img.Visibility = Visibility.Visible;
                    statusText.Visibility = Visibility.Collapsed;
                    loaded = true;
                }
                else
                {
                    statusText.Text = "图片加载失败（点击查看大图/原链）";
                }
            };

            container.Tapped += async (s, e) =>
            {
                e.Handled = true;
                if (!loaded && !ctx.AutoLoadImages)
                {
                    await doLoad();
                    return;
                }
                if (ctx.OnImageClicked != null)
                {
                    ctx.OnImageClicked(resolvedFull);
                }
            };

            panel.Children.Add(container);

            if (ctx.AutoLoadImages)
            {
                var ignored = doLoad();
            }
        }

        private static void AddLinkCard(string href, string label, StackPanel panel, RenderContext ctx)
        {
            var p = new Paragraph();
            p.Inlines.Add(CreateHyperlink(string.IsNullOrWhiteSpace(label) ? href : label, href, ctx, false));
            var rtb = new RichTextBlock
            {
                FontSize = ctx.BaseFontSize,
                Margin = new Thickness(0, 0, 0, 8)
            };
            rtb.Blocks.Add(p);
            panel.Children.Add(rtb);
        }

        private static bool ContainsBlockOrLargeImage(HtmlNode node)
        {
            for (int i = 0; i < node.Children.Count; i++)
            {
                HtmlNode c = node.Children[i];
                if (c.IsText) continue;
                if (BlockTags.Contains(c.Tag)) return true;
                if (c.Tag == "img" && !c.HasClass("emoji") && !c.HasClass("avatar")) return true;
                if (c.Tag == "a" && c.HasClass("lightbox")) return true;
                if (ContainsBlockOrLargeImage(c)) return true;
            }
            return false;
        }

        private static HtmlNode FindFirstTag(HtmlNode root, string tagName)
        {
            for (int i = 0; i < root.Children.Count; i++)
            {
                HtmlNode c = root.Children[i];
                if (!c.IsText)
                {
                    if (string.Equals(c.Tag, tagName, StringComparison.OrdinalIgnoreCase)) return c;
                    HtmlNode nested = FindFirstTag(c, tagName);
                    if (nested != null) return nested;
                }
            }
            return null;
        }

        private static string ExtractPlainText(HtmlNode node)
        {
            if (node.IsText) return node.Text;
            var sb = new StringBuilder();
            for (int i = 0; i < node.Children.Count; i++)
            {
                sb.Append(ExtractPlainText(node.Children[i]));
            }
            return sb.ToString();
        }

        private static string ExtractRawText(HtmlNode node)
        {
            if (node.IsText) return node.Text;
            if (node.Tag == "br") return "\n";
            var sb = new StringBuilder();
            for (int i = 0; i < node.Children.Count; i++)
            {
                sb.Append(ExtractRawText(node.Children[i]));
            }
            return sb.ToString();
        }

        private static string CleanInlineText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string decoded = WebUtility.HtmlDecode(raw);
            // Collapse raw HTML source newlines/tabs into single spaces
            decoded = decoded.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
            while (decoded.Contains("  "))
            {
                decoded = decoded.Replace("  ", " ");
            }
            return decoded;
        }

        // Lightweight, crash-proof HTML parser for Discourse cooked fragments
        private static HtmlNode ParseHtml(string html)
        {
            var root = new HtmlNode { Tag = "root" };
            var stack = new Stack<HtmlNode>();
            stack.Push(root);

            int i = 0;
            int len = html.Length;
            while (i < len)
            {
                int lt = html.IndexOf('<', i);
                if (lt < 0)
                {
                    string tail = html.Substring(i);
                    if (tail.Length > 0) stack.Peek().Children.Add(new HtmlNode { IsText = true, Text = tail });
                    break;
                }

                if (lt > i)
                {
                    stack.Peek().Children.Add(new HtmlNode { IsText = true, Text = html.Substring(i, lt - i) });
                }

                // Comment
                if (lt + 3 < len && html[lt + 1] == '!' && html[lt + 2] == '-' && html[lt + 3] == '-')
                {
                    int endComment = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    i = endComment >= 0 ? endComment + 3 : len;
                    continue;
                }

                int gt = FindTagEnd(html, lt + 1);
                if (gt < 0)
                {
                    stack.Peek().Children.Add(new HtmlNode { IsText = true, Text = html.Substring(lt) });
                    break;
                }

                string inside = html.Substring(lt + 1, gt - lt - 1).Trim();
                i = gt + 1;

                if (inside.Length == 0 || inside[0] == '!' || inside[0] == '?')
                {
                    continue;
                }

                if (inside[0] == '/')
                {
                    string closeName = inside.Substring(1).Trim().ToLowerInvariant();
                    // Pop until matching tag if present in stack
                    if (StackContainsTag(stack, closeName))
                    {
                        while (stack.Count > 1)
                        {
                            HtmlNode popped = stack.Pop();
                            if (popped.Tag == closeName) break;
                        }
                    }
                    continue;
                }

                bool selfClosing = inside.EndsWith("/");
                if (selfClosing)
                {
                    inside = inside.Substring(0, inside.Length - 1).Trim();
                }

                HtmlNode elem = ParseOpenTag(inside);
                if (elem == null) continue;

                stack.Peek().Children.Add(elem);
                if (!selfClosing && !VoidTags.Contains(elem.Tag))
                {
                    stack.Push(elem);
                }
            }

            return root;
        }

        private static bool StackContainsTag(Stack<HtmlNode> stack, string tagName)
        {
            foreach (HtmlNode n in stack)
            {
                if (n.Tag == tagName) return true;
            }
            return false;
        }

        private static int FindTagEnd(string html, int start)
        {
            bool inSingle = false;
            bool inDouble = false;
            for (int j = start; j < html.Length; j++)
            {
                char c = html[j];
                if (c == '"' && !inSingle) inDouble = !inDouble;
                else if (c == '\'' && !inDouble) inSingle = !inSingle;
                else if (c == '>' && !inSingle && !inDouble) return j;
            }
            return -1;
        }

        private static HtmlNode ParseOpenTag(string inside)
        {
            int idx = 0;
            int len = inside.Length;
            while (idx < len && !char.IsWhiteSpace(inside[idx])) idx++;
            string tagName = inside.Substring(0, idx).ToLowerInvariant();
            if (string.IsNullOrEmpty(tagName)) return null;

            var node = new HtmlNode { Tag = tagName };

            while (idx < len)
            {
                while (idx < len && char.IsWhiteSpace(inside[idx])) idx++;
                if (idx >= len) break;

                int nameStart = idx;
                while (idx < len && inside[idx] != '=' && !char.IsWhiteSpace(inside[idx])) idx++;
                string attrName = inside.Substring(nameStart, idx - nameStart).ToLowerInvariant();

                while (idx < len && char.IsWhiteSpace(inside[idx])) idx++;
                string attrVal = "";
                if (idx < len && inside[idx] == '=')
                {
                    idx++;
                    while (idx < len && char.IsWhiteSpace(inside[idx])) idx++;
                    if (idx < len && (inside[idx] == '"' || inside[idx] == '\''))
                    {
                        char quote = inside[idx++];
                        int valStart = idx;
                        while (idx < len && inside[idx] != quote) idx++;
                        attrVal = WebUtility.HtmlDecode(inside.Substring(valStart, idx - valStart));
                        if (idx < len) idx++;
                    }
                    else
                    {
                        int valStart = idx;
                        while (idx < len && !char.IsWhiteSpace(inside[idx])) idx++;
                        attrVal = WebUtility.HtmlDecode(inside.Substring(valStart, idx - valStart));
                    }
                }
                if (!string.IsNullOrEmpty(attrName))
                {
                    node.Attrs[attrName] = attrVal;
                }
            }

            return node;
        }
    }
}
