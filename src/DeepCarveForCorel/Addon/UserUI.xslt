<?xml version="1.0"?>
<!-- DeepCarve for CorelDRAW: adds the "DeepCarve Orders", "DeepCarve" (the floating DeepCarve window, not a docker),
     "DeepCarve Tools", "DeepCarve Shape Builder", "3D Proof", "DeepCarve Pricing", "DeepCarve Band" (2026-12-14) and "DeepCarve Settings" entries to Window > Dockers, and the
     DeepCarve menu to the menu bar (after Help), in the current workspace. CorelDRAW applies this once per
     workspace; every addition is skipped when it is already there. (A workspace this was applied to before the
     DeepCarve menu existed gets the menu from tools\make-workspace.ps1 -Update for the DeepCarve workspace, or from
     the add-on itself for the session: Workspace\DeepCarveMenu.cs.) -->
<xsl:stylesheet version="1.0"
                xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:frmwrk="Corel Framework Data"
                exclude-result-prefixes="frmwrk">
  <xsl:output method="xml" encoding="UTF-8" indent="yes"/>

  <frmwrk:uiconfig>
    <frmwrk:compositeNode xPath="/uiConfig/commandBars/commandBarData[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332']"/>
    <frmwrk:compositeNode xPath="/uiConfig/commandBars/commandBarData[@guid='f3016f3c-2847-4557-b61a-a2d05319cf18']"/>
    <frmwrk:compositeNode xPath="/uiConfig/frame"/>
  </frmwrk:uiconfig>

  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>

  <!-- Append to the Dockers menu (once) -->
  <xsl:template match="commandBarData[@guid='3eaa9bbe-28fd-4672-9128-02974ee96332']/menu">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(./item[@guidRef='fe84c719-73a6-4d0b-9c73-479431f21393'])">
        <item guidRef="fe84c719-73a6-4d0b-9c73-479431f21393"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='e93b6d20-7a41-4c8f-a5d2-1f6c8b0e4d77'])">
        <item guidRef="e93b6d20-7a41-4c8f-a5d2-1f6c8b0e4d77"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='830435b8-d55e-4447-b0cd-1c467e45d98f'])">
        <item guidRef="830435b8-d55e-4447-b0cd-1c467e45d98f"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='aa42a79b-f2bc-4de3-bd58-75f692fde6c8'])">
        <item guidRef="aa42a79b-f2bc-4de3-bd58-75f692fde6c8"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='f57ce61b-7e18-46ff-92e1-47b3adecbf8e'])">
        <item guidRef="f57ce61b-7e18-46ff-92e1-47b3adecbf8e"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='5bf82ec5-1290-44f6-a2db-f510162ecff8'])">
        <item guidRef="5bf82ec5-1290-44f6-a2db-f510162ecff8"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='98b21060-1d54-4a7f-904c-20a9532a0a67'])">
        <item guidRef="98b21060-1d54-4a7f-904c-20a9532a0a67"/>
      </xsl:if>
      <xsl:if test="not(./item[@guidRef='dde56d14-1179-499c-aaa8-72564f297c9c'])">
        <item guidRef="dde56d14-1179-499c-aaa8-72564f297c9c"/>
      </xsl:if>
    </xsl:copy>
  </xsl:template>

  <!-- The DeepCarve window floats on its own since 2026-12-07 and is no longer a docker (Docker\WindowFloat.cs): a
       place this workspace recorded for its old docker (0d2ce4a1) is dropped. Its Window > Dockers entry (dde56d14)
       stays and shows or hides the floating window. -->
  <xsl:template match="dockerData[@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>
  <xsl:template match="container[@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>
  <xsl:template match="@selectedView[.='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>
  <!-- a docker group, or a floating frame, that held only the old docker would be left empty: it is dropped whole -->
  <xsl:template match="viewHost[dockerData[@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1'] and not(dockerData[not(@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1')])]"/>
  <xsl:template match="float/frame[.//dockerData[@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1'] and not(.//dockerData[not(@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1')]) and not(.//toolbar)]"/>

  <!-- The DeepCarve menu in the menu bar: right after Help (item 71f8ffd6), in each menu-bar mode that has Help (once) -->
  <xsl:template match="commandBarData[@guid='f3016f3c-2847-4557-b61a-a2d05319cf18']/menubar/modeData">
    <xsl:copy>
      <xsl:apply-templates select="@*"/>
      <xsl:variable name="has" select="boolean(item[@guidRef='0d4aa852-0fc0-44e6-80d4-eb7c93ca2eb6'])"/>
      <xsl:for-each select="node()">
        <xsl:apply-templates select="."/>
        <xsl:if test="not($has) and self::item[@guidRef='71f8ffd6-46bd-43a3-8256-5412bc2d7741']">
          <item guidRef="0d4aa852-0fc0-44e6-80d4-eb7c93ca2eb6"/>
        </xsl:if>
      </xsl:for-each>
    </xsl:copy>
  </xsl:template>

</xsl:stylesheet>
