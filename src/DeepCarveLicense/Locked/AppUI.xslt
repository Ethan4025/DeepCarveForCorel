<?xml version="1.0"?>
<!-- DeepCarve for CorelDRAW, LOCKED (branch convention-trial; docs\Trial-Merge.md). Put in place of AppUI.xslt by
     DeepCarveLicenseHelper.exe when the trial is over and no subscription is signed in: the DeepCarve Orders docker
     (same guid, so the DeepCarve workspace shows it where DeepCarve was) hosts only the prompt
     DeepCarve.Licensing.LockedDocker from DeepCarveLicense.dll. A restore puts the normal AppUI.xslt back. -->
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

      <!-- Window > Dockers > DeepCarve Orders (the same entry as before) -->
      <itemData guid="fe84c719-73a6-4d0b-9c73-479431f21393" noBmpOnMenu="true"
                type="checkButton"
                check="*Docker('e6ab395f-e56f-403b-a33b-770406ce73fb')"
                dynamicCategory="2cc24a3e-fe24-4708-9a74-9c75406eebcd"
                userCaption="DeepCarve Orders"
                enable="true"/>

      <!-- the prompt: "Your 30-day DeepCarve trial has ended ...", Sign in, Visit deepcarve.online -->
      <itemData guid="1e3f28cd-c934-4791-9c99-29b5a57ccc3b"
                type="wpfhost"
                hostedType="Addons\DeepCarve\DeepCarveLicense.dll,DeepCarve.Licensing.LockedDocker"
                enable="true"/>
    </xsl:copy>
  </xsl:template>

  <xsl:template match="uiConfig/dockers">
    <xsl:copy>
      <xsl:apply-templates select="node()|@*"/>
      <dockerData guid="e6ab395f-e56f-403b-a33b-770406ce73fb"
                  userCaption="DeepCarve Orders"
                  wantReturn="true"
                  focusStyle="noThrow">
        <container>
          <item dock="fill" margin="0,0,0,0" guidRef="1e3f28cd-c934-4791-9c99-29b5a57ccc3b"/>
        </container>
      </dockerData>
    </xsl:copy>
  </xsl:template>
</xsl:stylesheet>
