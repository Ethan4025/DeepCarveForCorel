<?xml version="1.0"?>
<!-- DeepCarve for CorelDRAW: defines the seven dockers (DeepCarve Orders, DeepCarve Tools, Shape Builder, 3D Proof, DeepCarve Pricing, Band, DeepCarve Settings), their hosted WPF controls, their menu buttons
     and the buttons of the floating DeepCarve window (a window of the add-on, never a docker: Docker\WindowFloat.cs), the
     DeepCarve Tools toolbar's control and the DeepCarve menu of the menu bar, for all workspaces.
     (The DeepCarve menu is put into a workspace's menu bar by UserUI.xslt and tools\make-workspace.ps1.) -->
<xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:frmwrk="Corel Framework Data">
  <xsl:output method="xml" encoding="UTF-8" indent="yes"/>

  <frmwrk:uiconfig>
    <frmwrk:applicationInfo userConfiguration="true" />
  </frmwrk:uiconfig>

  <xsl:template match="node()|@*">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
    </xsl:copy>
  </xsl:template>

  <xsl:template match="uiConfig/items">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>

      <!-- Button that shows/hides the DeepCarve Orders docker -->
      <itemData guid="fe84c719-73a6-4d0b-9c73-479431f21393" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('e6ab395f-e56f-403b-a33b-770406ce73fb')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Orders"
                enable="true"/>

      <!-- (The first DeepCarve toolbar, item b71e68c4: menu, Orders, Proof, Plot file, Save artboard,
           Settings, was retired; tools\make-workspace.ps1 -Update takes it out of the workspace.) -->

      <!-- The WPF control hosted in the DeepCarve Orders docker -->
      <itemData guid="1e3f28cd-c934-4791-9c99-29b5a57ccc3b"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.DockerUI"
                enable="true"/>

      <!-- The DeepCarve Tools toolbar: one hosted control that draws the drop-downs of design tools
           (Granite, Paint, Panels, Lettering, Shapes, Effects, Design, Library, Emblems, Lines, Plot, Arrange), Help and Settings: Workspace\ToolsToolbarHost.cs. -->
      <itemData guid="8d4e2a17-3c6b-4f0e-b1a9-6e2d7c5f9b31"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.Workspace.ToolsToolbarHost"
                enable="true"/>

      <!-- The WPF control hosted in the DeepCarve Tools docker (Tools\ToolsDocker.cs) -->
      <itemData guid="c2a7e941-5f3d-4b62-8e1c-0a9b4d7f3e25"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.Tools.ToolsDocker"
                enable="true"/>

      <!-- Button that shows/hides the DeepCarve Tools docker -->
      <itemData guid="e93b6d20-7a41-4c8f-a5d2-1f6c8b0e4d77" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('5b0f3c51-8d2e-4b8f-9a63-2f7c1d4e6a90')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Tools"
                enable="true"/>

      <!-- The DeepCarve window floats on its own since 2026-12-07 (owner: it must never dock): it is a window of the
           add-on (Docker\WindowFloat.cs), not a docker, so its hosted-control item (f6e2b6b0) and its docker
           (0d2ce4a1) are gone; the templates at the end drop any copy of them. -->

      <!-- Button that shows/hides the floating DeepCarve window (Window > Dockers) -->
      <itemData guid="dde56d14-1179-499c-aaa8-72564f297c9c" noBmpOnMenu="true"
                type="checkButton"
                check="*Bind(DataSource=DeepCarveMenuDS;Path=WindowShown)"
                onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Window)"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve"
                enable="true"/>

      <!-- The WPF control hosted in the DeepCarve Shape Builder docker (ShapeBuilder\ShapeBuilderDocker.cs) -->
      <itemData guid="c6840064-9f3a-4704-9904-e01b4a25b05d"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.ShapeBuilder.ShapeBuilderDocker"
                enable="true"/>

      <!-- Button that shows/hides the DeepCarve Shape Builder docker (Window > Dockers) -->
      <itemData guid="830435b8-d55e-4447-b0cd-1c467e45d98f" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('493d68a7-b987-4997-b6f3-2196916ba016')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Shape Builder"
                enable="true"/>

      <!-- The WPF control hosted in the 3D Proof docker (Proof3D\Proof3DDocker.cs, 2026-12-07) -->
      <itemData guid="267393a0-3b91-4583-8ebc-251eb66cdd72"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.Proof3D.Proof3DDocker"
                enable="true"/>

      <!-- Button that shows/hides the 3D Proof docker (Window > Dockers) -->
      <itemData guid="aa42a79b-f2bc-4de3-bd58-75f692fde6c8" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('b6559d4b-548c-41f6-8fe8-f19857860c9b')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="3D Proof"
                enable="true"/>

      <!-- The WPF control hosted in the DeepCarve Pricing docker (Pricing\PricingDocker.cs; owner, 2026-12-09) -->
      <itemData guid="4bc166f1-d40b-4945-bb7f-f8c76256de20"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.Pricing.PricingDocker"
                enable="true"/>

      <!-- Button that shows/hides the DeepCarve Pricing docker (Window > Dockers) -->
      <itemData guid="f57ce61b-7e18-46ff-92e1-47b3adecbf8e" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('27d89efd-77ca-4894-b5a4-e027d1d65f2a')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Pricing"
                enable="true"/>

      <!-- The WPF control hosted in the Band docker (Tools\Bands\BandDocker.cs; docs\BandBuilder-Plan.md B5 step 6, 2026-12-14) -->
      <itemData guid="3a88f939-8857-401c-8435-5e11c5a0bfff"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.Tools.BandDocker"
                enable="true"/>

      <!-- Button that shows/hides the Band docker (Window > Dockers) -->
      <itemData guid="5bf82ec5-1290-44f6-a2db-f510162ecff8" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('28b423e4-1243-4827-b3c3-c7cc140fbb78')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Band"
                enable="true"/>

      <!-- The WPF control hosted in the DeepCarve Settings docker (Docker\SettingsDocker.cs) -->
      <itemData guid="1a698b7a-947b-4eed-95da-b3d9e3fec2ee"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarve.dll,DeepCarve.Corel.SettingsDocker"
                enable="true"/>

      <!-- Button that shows/hides the DeepCarve Settings docker (Window > Dockers) -->
      <itemData guid="98b21060-1d54-4a7f-904c-20a9532a0a67" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('1b8e26af-ec35-431c-a2c1-e3341118ad9d')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Settings"
                enable="true"/>

      <!-- ===================== The DeepCarve menu (menu bar, after Help) ===================== -->
      <!-- Its entries call the add-on through the data source DeepCarveMenuDS (Workspace\DeepCarveMenu.cs), which
           the add-on registers when its toolbar or a docker loads. A group entry opens the same drop-down as the
           DeepCarve Tools toolbar's, at the mouse pointer. -->
      <itemData guid="0d4aa852-0fc0-44e6-80d4-eb7c93ca2eb6" noBmpOnMenu="true"
                type="flyout" flyoutBarRef="2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8"
                userCaption="DeepCarve" enable="true"/>

      <itemData guid="12b82eac-4098-4769-b5ba-f4b7c1361928" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Granite" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Granite)"/>
      <!-- Paint, Design and Library (owner, 2026-12-06; the Library is empty for now) -->
      <itemData guid="8e6f5119-ea23-4a84-a5da-bb382f58a1e3" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Paint" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Paint)"/>
      <!-- Effects (owner, 2026-12-06): chisel bevel, remove bevels, hide / show effects -->
      <itemData guid="9eae5f6f-b084-4729-8817-7bb592369ac6" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Effects" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Effects)"/>
      <itemData guid="226004a3-5f66-4e4f-87bb-7b11a185efba" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Design" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Design)"/>
      <itemData guid="11357510-b60c-4a67-b3cb-cdab5d5955dd" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Library" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Library)"/>
      <!-- Emblems (owner Q1, 2026-12-08: its own drop-down; emblems round 1, 2026-12-09): Mark as emblem, Not an emblem -->
      <itemData guid="960fe31f-c485-43f2-baf5-19b282d7b916" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Emblems" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Emblems)"/>
      <itemData guid="b31d571f-0b4d-47f5-b0d8-e94337f9e64b" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Panels" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Panels)"/>
      <itemData guid="73d67011-3dcf-4444-a152-a47bec450b71" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Lettering" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Lettering)"/>
      <itemData guid="d0a2d56e-0b49-4a6b-8dfa-6cf5815749a8" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Shapes" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Shapes)"/>
      <itemData guid="fd37c7b1-9d0e-4bad-8224-22028b7b0375" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Lines" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Lines)"/>
      <itemData guid="0e2914df-c17d-4fb0-a8cd-00a5c6c401db" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Plot" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Plot)"/>
      <itemData guid="bfedbbcb-a16d-4d93-b2c1-ffed562f78bd" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Arrange" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Arrange)"/>
      <!-- opens the Shape Builder docker (with the selected stone, when one is selected) -->
      <itemData guid="41a23fc3-be42-4c9f-a2d8-dabc20cc7046" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Shape Builder" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=ShapeBuilder)"/>
      <!-- opens the 3D Proof docker and shows the drawing's stones (2026-12-07) -->
      <itemData guid="514ec90b-42d6-4169-b0a0-3b389162b7f3" noBmpOnMenu="true" type="button" enable="true"
                userCaption="3D Proof" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Proof3D)"/>
      <!-- opens the DeepCarve Pricing docker (owner, 2026-12-09) -->
      <itemData guid="0a2892d5-c7be-410f-828f-b251fb68fab0" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Pricing" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Pricing)"/>
      <!-- Make proof (owner, 2026-12-09): the Proofs tab is gone, so the menu starts a proof of the open order (as the
           order screen's Proof does); runs the docker's "proof" command -->
      <itemData guid="dfc124e1-132d-4723-9841-33f6733c23b6" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Make proof" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Proof)"/>

      <!-- shown / hidden by CorelDRAW itself (no add-on code needed): they also load the add-on -->
      <itemData guid="b236255b-e48e-4c30-bb93-b6e64a568eb9" noBmpOnMenu="true" type="checkButton"
                check="*Docker('e6ab395f-e56f-403b-a33b-770406ce73fb')"
                userCaption="Show DeepCarve Orders docker" enable="true"/>
      <itemData guid="8df92c8d-8363-4639-9994-454a615f9f18" noBmpOnMenu="true" type="checkButton"
                check="*Docker('5b0f3c51-8d2e-4b8f-9a63-2f7c1d4e6a90')"
                userCaption="Show DeepCarve Tools docker" enable="true"/>
      <!-- the floating DeepCarve window (not a docker): through the add-on -->
      <itemData guid="207edabc-a32e-4c6c-ab8b-3c127afd60ff" noBmpOnMenu="true" type="checkButton"
                check="*Bind(DataSource=DeepCarveMenuDS;Path=WindowShown)"
                onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Window)"
                userCaption="Show DeepCarve window" enable="true"/>

      <itemData guid="80453cc3-b91d-4cfb-abbd-ad219399c05b" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Settings" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Settings)"/>
      <itemData guid="edcd960a-ab4b-42a8-b2c6-4f495716391a" noBmpOnMenu="true" type="button" enable="true"
                userCaption="Help" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Help)"/>
      <itemData guid="c3b0b877-ef5f-49a4-9563-71ef7a5951d5" noBmpOnMenu="true" type="button" enable="true"
                userCaption="DeepCarve Files" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=Files)"/>
      <itemData guid="50b5fc85-5268-4b22-80d1-b58b7b4f77c1" noBmpOnMenu="true" type="button" enable="true"
                userCaption="About DeepCarve" onInvoke="*Bind(DataSource=DeepCarveMenuDS;Path=About)"/>
    </xsl:copy>
  </xsl:template>

  <!-- The DeepCarve menu's contents (once) -->
  <xsl:template match="uiConfig/commandBars">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <xsl:if test="not(commandBarData[@guid='2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8'])">
        <commandBarData guid="2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8" type="menu" nonLocalizableName="DeepCarve" flyout="true">
          <menu>
            <item guidRef="12b82eac-4098-4769-b5ba-f4b7c1361928"/>
            <item guidRef="8e6f5119-ea23-4a84-a5da-bb382f58a1e3"/>
            <item guidRef="b31d571f-0b4d-47f5-b0d8-e94337f9e64b"/>
            <item guidRef="73d67011-3dcf-4444-a152-a47bec450b71"/>
            <item guidRef="d0a2d56e-0b49-4a6b-8dfa-6cf5815749a8"/>
            <item guidRef="41a23fc3-be42-4c9f-a2d8-dabc20cc7046"/>
            <item guidRef="9eae5f6f-b084-4729-8817-7bb592369ac6"/>
            <item guidRef="514ec90b-42d6-4169-b0a0-3b389162b7f3"/>
            <item guidRef="0a2892d5-c7be-410f-828f-b251fb68fab0"/>
            <item guidRef="dfc124e1-132d-4723-9841-33f6733c23b6"/>
            <item guidRef="226004a3-5f66-4e4f-87bb-7b11a185efba"/>
            <item guidRef="11357510-b60c-4a67-b3cb-cdab5d5955dd"/>
            <item guidRef="960fe31f-c485-43f2-baf5-19b282d7b916"/>
            <item guidRef="fd37c7b1-9d0e-4bad-8224-22028b7b0375"/>
            <item guidRef="0e2914df-c17d-4fb0-a8cd-00a5c6c401db"/>
            <item guidRef="bfedbbcb-a16d-4d93-b2c1-ffed562f78bd"/>
            <item guidRef="266435b4-6e53-460f-9fa7-f45be187d400"/>
            <item guidRef="b236255b-e48e-4c30-bb93-b6e64a568eb9"/>
            <item guidRef="8df92c8d-8363-4639-9994-454a615f9f18"/>
            <item guidRef="207edabc-a32e-4c6c-ab8b-3c127afd60ff"/>
            <item guidRef="266435b4-6e53-460f-9fa7-f45be187d400"/>
            <item guidRef="80453cc3-b91d-4cfb-abbd-ad219399c05b"/>
            <item guidRef="edcd960a-ab4b-42a8-b2c6-4f495716391a"/>
            <item guidRef="c3b0b877-ef5f-49a4-9563-71ef7a5951d5"/>
            <item guidRef="266435b4-6e53-460f-9fa7-f45be187d400"/>
            <item guidRef="50b5fc85-5268-4b22-80d1-b58b7b4f77c1"/>
          </menu>
        </commandBarData>
      </xsl:if>
    </xsl:copy>
  </xsl:template>

  <!-- A DeepCarve menu made before the Shape Builder existed: its entry goes in after Shapes (once). One made before
       Paint, Design and Library (2026-12-06): Paint goes in after Granite, Design and Library after the Shape Builder
       (once each); with no Granite or Shapes entry to follow, they go at the end. One made before Effects (round 2,
       2026-12-06): Effects goes in right after the Shape Builder, before Design. One made before the DeepCarve window
       (2026-12-06): "Show DeepCarve window" goes in after "Show DeepCarve Tools docker", or at the end. One made before
       Emblems (2026-12-09): Emblems goes in right after the Library (once). -->
  <xsl:template match="uiConfig/commandBars/commandBarData[@guid='2c9cb03a-2aa6-4011-8dcc-8ce7592eaef8']/menu">
    <xsl:copy>
      <xsl:apply-templates select="@*"/>
      <xsl:variable name="has" select="boolean(item[@guidRef='41a23fc3-be42-4c9f-a2d8-dabc20cc7046'])"/>
      <xsl:variable name="shapes" select="boolean(item[@guidRef='d0a2d56e-0b49-4a6b-8dfa-6cf5815749a8'])"/>
      <xsl:variable name="granite" select="boolean(item[@guidRef='12b82eac-4098-4769-b5ba-f4b7c1361928'])"/>
      <xsl:variable name="hasPaint" select="boolean(item[@guidRef='8e6f5119-ea23-4a84-a5da-bb382f58a1e3'])"/>
      <xsl:variable name="hasDesign" select="boolean(item[@guidRef='226004a3-5f66-4e4f-87bb-7b11a185efba'])"/>
      <xsl:variable name="hasLibrary" select="boolean(item[@guidRef='11357510-b60c-4a67-b3cb-cdab5d5955dd'])"/>
      <!-- Emblems (2026-12-09): right after the Library, where the Library is already there or is added here too (once) -->
      <xsl:variable name="hasEmblems" select="boolean(item[@guidRef='960fe31f-c485-43f2-baf5-19b282d7b916'])"/>
      <xsl:variable name="hasEffects" select="boolean(item[@guidRef='9eae5f6f-b084-4729-8817-7bb592369ac6'])"/>
      <xsl:variable name="hasWindow" select="boolean(item[@guidRef='207edabc-a32e-4c6c-ab8b-3c127afd60ff'])"/>
      <!-- 3D Proof (2026-12-07): right after Effects; where Effects is added here too, right after that one (once) -->
      <xsl:variable name="has3d" select="boolean(item[@guidRef='514ec90b-42d6-4169-b0a0-3b389162b7f3'])"/>
      <!-- Pricing (owner, 2026-12-09): right after 3D Proof when the menu has it, else at the end (once) -->
      <xsl:variable name="hasPricing" select="boolean(item[@guidRef='0a2892d5-c7be-410f-828f-b251fb68fab0'])"/>
      <!-- Make proof (owner, 2026-12-09): right after Pricing, wherever Pricing is or is put (once) -->
      <xsl:variable name="hasProof" select="boolean(item[@guidRef='dfc124e1-132d-4723-9841-33f6733c23b6'])"/>
      <xsl:for-each select="node()">
        <xsl:apply-templates select="."/>
        <xsl:if test="not($hasPricing) and self::item[@guidRef='514ec90b-42d6-4169-b0a0-3b389162b7f3']">
          <item guidRef="0a2892d5-c7be-410f-828f-b251fb68fab0"/>
          <xsl:if test="not($hasProof)">
            <item guidRef="dfc124e1-132d-4723-9841-33f6733c23b6"/>
          </xsl:if>
        </xsl:if>
        <xsl:if test="not($hasProof) and self::item[@guidRef='0a2892d5-c7be-410f-828f-b251fb68fab0']">
          <item guidRef="dfc124e1-132d-4723-9841-33f6733c23b6"/>
        </xsl:if>
        <xsl:if test="not($hasPaint) and self::item[@guidRef='12b82eac-4098-4769-b5ba-f4b7c1361928']">
          <item guidRef="8e6f5119-ea23-4a84-a5da-bb382f58a1e3"/>
        </xsl:if>
        <xsl:if test="not($hasEmblems) and self::item[@guidRef='11357510-b60c-4a67-b3cb-cdab5d5955dd']">
          <item guidRef="960fe31f-c485-43f2-baf5-19b282d7b916"/>
        </xsl:if>
        <xsl:if test="not($has3d) and $hasEffects and self::item[@guidRef='9eae5f6f-b084-4729-8817-7bb592369ac6']">
          <item guidRef="514ec90b-42d6-4169-b0a0-3b389162b7f3"/>
        </xsl:if>
        <xsl:if test="(not($has) and self::item[@guidRef='d0a2d56e-0b49-4a6b-8dfa-6cf5815749a8']) or ($has and self::item[@guidRef='41a23fc3-be42-4c9f-a2d8-dabc20cc7046'])">
          <xsl:if test="not($has)">
            <item guidRef="41a23fc3-be42-4c9f-a2d8-dabc20cc7046"/>
          </xsl:if>
          <xsl:if test="not($hasEffects)">
            <item guidRef="9eae5f6f-b084-4729-8817-7bb592369ac6"/>
            <xsl:if test="not($has3d)">
              <item guidRef="514ec90b-42d6-4169-b0a0-3b389162b7f3"/>
            </xsl:if>
          </xsl:if>
          <xsl:if test="not($hasDesign)">
            <item guidRef="226004a3-5f66-4e4f-87bb-7b11a185efba"/>
          </xsl:if>
          <xsl:if test="not($hasLibrary)">
            <item guidRef="11357510-b60c-4a67-b3cb-cdab5d5955dd"/>
            <xsl:if test="not($hasEmblems)">
              <item guidRef="960fe31f-c485-43f2-baf5-19b282d7b916"/>
            </xsl:if>
          </xsl:if>
        </xsl:if>
        <xsl:if test="not($hasWindow) and self::item[@guidRef='8df92c8d-8363-4639-9994-454a615f9f18']">
          <item guidRef="207edabc-a32e-4c6c-ab8b-3c127afd60ff"/>
        </xsl:if>
      </xsl:for-each>
      <xsl:if test="not($hasWindow) and not(item[@guidRef='8df92c8d-8363-4639-9994-454a615f9f18'])">
        <item guidRef="207edabc-a32e-4c6c-ab8b-3c127afd60ff"/>
      </xsl:if>
      <xsl:if test="not($hasPricing) and not($has3d)">
        <item guidRef="0a2892d5-c7be-410f-828f-b251fb68fab0"/>
        <xsl:if test="not($hasProof)">
          <item guidRef="dfc124e1-132d-4723-9841-33f6733c23b6"/>
        </xsl:if>
      </xsl:if>
      <xsl:if test="not($hasPaint) and not($granite)">
        <item guidRef="8e6f5119-ea23-4a84-a5da-bb382f58a1e3"/>
      </xsl:if>
      <xsl:if test="not($has) and not($shapes)">
        <item guidRef="41a23fc3-be42-4c9f-a2d8-dabc20cc7046"/>
        <xsl:if test="not($hasEffects)">
          <item guidRef="9eae5f6f-b084-4729-8817-7bb592369ac6"/>
          <xsl:if test="not($has3d)">
            <item guidRef="514ec90b-42d6-4169-b0a0-3b389162b7f3"/>
          </xsl:if>
        </xsl:if>
        <xsl:if test="not($hasDesign)">
          <item guidRef="226004a3-5f66-4e4f-87bb-7b11a185efba"/>
        </xsl:if>
        <xsl:if test="not($hasLibrary)">
          <item guidRef="11357510-b60c-4a67-b3cb-cdab5d5955dd"/>
          <xsl:if test="not($hasEmblems)">
            <item guidRef="960fe31f-c485-43f2-baf5-19b282d7b916"/>
          </xsl:if>
        </xsl:if>
      </xsl:if>
    </xsl:copy>
  </xsl:template>

  <xsl:template match="uiConfig/dockers">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>

      <!-- DeepCarve Orders: orders, proofs and plot files (Docker\DockerUI.cs). Captioned "DeepCarve" before 2026-12-06. -->
      <dockerData guid="e6ab395f-e56f-403b-a33b-770406ce73fb"
                  userCaption="DeepCarve Orders"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="1e3f28cd-c934-4791-9c99-29b5a57ccc3b"/>
        </container>
      </dockerData>

      <!-- (The DeepCarve window was a docker here, 0d2ce4a1, until 2026-12-07. It now floats on its own and never docks:
           Docker\WindowFloat.cs.) -->

      <dockerData guid="5b0f3c51-8d2e-4b8f-9a63-2f7c1d4e6a90"
                  userCaption="DeepCarve Tools"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="c2a7e941-5f3d-4b62-8e1c-0a9b4d7f3e25"/>
        </container>
      </dockerData>

      <!-- The Shape Builder: its own docker. The UI config has no float or size for a docker: the add-on floats it
           and makes it large the first time it opens (ShapeBuilderDocker.PlaceOnce). -->
      <dockerData guid="493d68a7-b987-4997-b6f3-2196916ba016"
                  userCaption="DeepCarve Shape Builder"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="c6840064-9f3a-4704-9904-e01b4a25b05d"/>
        </container>
      </dockerData>

      <!-- 3D Proof (2026-12-07): a viewer of the drawing's Shape Builder stones in 3D, its own docker -->
      <dockerData guid="b6559d4b-548c-41f6-8fe8-f19857860c9b"
                  userCaption="3D Proof"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="267393a0-3b91-4583-8ebc-251eb66cdd72"/>
        </container>
      </dockerData>

      <!-- DeepCarve Pricing (owner, 2026-12-09): the shop's table of our names against DeepCarve's, and the weekly price copy -->
      <dockerData guid="27d89efd-77ca-4894-b5a4-e027d1d65f2a"
                  userCaption="DeepCarve Pricing"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="4bc166f1-d40b-4945-bb7f-f8c76256de20"/>
        </container>
      </dockerData>

      <!-- Band (2026-12-14): the band builder's window beside the drawing (Design > Band opens it; docs\BandBuilder-Plan.md) -->
      <dockerData guid="28b423e4-1243-4827-b3c3-c7cc140fbb78"
                  userCaption="DeepCarve Band"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="3a88f939-8857-401c-8435-5e11c5a0bfff"/>
        </container>
      </dockerData>

      <!-- DeepCarve Settings: every design tool setting, the shop folder and the granite library, in sections -->
      <dockerData guid="1b8e26af-ec35-431c-a2c1-e3341118ad9d"
                  userCaption="DeepCarve Settings"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="1a698b7a-947b-4eed-95da-b3d9e3fec2ee"/>
        </container>
      </dockerData>
    </xsl:copy>
  </xsl:template>

  <!-- The DeepCarve window is no longer a docker (2026-12-07; it only floats, Docker\WindowFloat.cs). Any copy of its
       old docker (0d2ce4a1) or of its old hosted control (f6e2b6b0), and any place recorded for that docker, is dropped
       here, so no dockable copy of it can come back. (tools\make-workspace.ps1 step 2h does the same in the DeepCarve
       workspace file, and Addon\UserUI.xslt in workspaces it is applied to.) -->
  <xsl:template match="dockerData[@guid='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>
  <xsl:template match="dockerData[@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>
  <xsl:template match="container[@guidRef='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>
  <xsl:template match="itemData[@guid='f6e2b6b0-a3bc-487d-8a3e-e3fbefdfa9d5']"/>
  <xsl:template match="@selectedView[.='0d2ce4a1-6397-4478-ae11-28ffb30b99b1']"/>

</xsl:stylesheet>
